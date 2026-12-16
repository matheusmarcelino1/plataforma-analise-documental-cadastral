using Amazon.Runtime;
using Amazon.SQS;
using AnaliseDocumental.Application.Abstractions.Notificacoes;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Notificacoes.Services;
using AnaliseDocumental.Infrastructure.Messaging.Sqs;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;
using AnaliseDocumental.Notificacoes.Worker;
using MongoDB.Driver;

var builder = Host.CreateApplicationBuilder(args);

var mongoConnectionString =
    builder.Configuration["MongoDb:ConnectionString"]
    ?? throw new InvalidOperationException(
        "MongoDb:ConnectionString nao configurado.");

var mongoDatabaseName =
    builder.Configuration["MongoDb:DatabaseName"]
    ?? throw new InvalidOperationException(
        "MongoDb:DatabaseName nao configurado.");

var sqsProvider = builder.Configuration["Sqs:Provider"]?.Trim() ?? "ElasticMq";
var sqsAws = string.Equals(sqsProvider, "Aws", StringComparison.OrdinalIgnoreCase);
var sqsLocal = string.Equals(sqsProvider, "ElasticMq", StringComparison.OrdinalIgnoreCase);
if (!sqsAws && !sqsLocal)
{
    throw new InvalidOperationException("Sqs:Provider deve ser ElasticMq ou Aws.");
}

var sqsQueueUrl = builder.Configuration["Sqs:QueueUrl"]
    ?? throw new InvalidOperationException("Sqs:QueueUrl nao configurada.");
var sqsRegion = builder.Configuration["Sqs:Region"]
    ?? throw new InvalidOperationException("Sqs:Region nao configurada.");
var sqsServiceUrl = builder.Configuration["Sqs:ServiceUrl"];

if (sqsAws)
{
    // Protecao contra publicar acidentalmente na AWS com configuracao local.
    if (!builder.Configuration.GetValue<bool>("Sqs:PermitirAwsReal"))
        throw new InvalidOperationException("SQS AWS requer Sqs:PermitirAwsReal=true.");

    if (!string.IsNullOrWhiteSpace(sqsServiceUrl))
        throw new InvalidOperationException("No modo AWS, remova Sqs:ServiceUrl (endpoint local).");

    var conta = builder.Configuration["Sqs:AwsAccountId"];
    var nomeFila = builder.Configuration["Sqs:AwsQueueName"];
    if (string.IsNullOrWhiteSpace(conta) ||
        !System.Text.RegularExpressions.Regex.IsMatch(conta, @"^[0-9]{12}$") ||
        string.IsNullOrWhiteSpace(nomeFila) || nomeFila.Length > 80 ||
        !System.Text.RegularExpressions.Regex.IsMatch(nomeFila, @"^[A-Za-z0-9_-]+(?:\.fifo)?$") ||
        !System.Text.RegularExpressions.Regex.IsMatch(sqsRegion, @"^[a-z]{2}-[a-z]+-[0-9]+$"))
        throw new InvalidOperationException("Identidade, fila ou regiao AWS invalidas.");

    var urlEsperada = $"https://sqs.{sqsRegion}.amazonaws.com/{conta}/{nomeFila}";
    if (!string.Equals(sqsQueueUrl, urlEsperada, StringComparison.Ordinal))
        throw new InvalidOperationException("Sqs:QueueUrl nao corresponde a conta, regiao e fila configuradas.");

    // Em desenvolvimento, so permite banco e fila exclusivos de homologacao.
    if (builder.Environment.IsDevelopment())
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                mongoDatabaseName, @"^analise_documental_aws_sqs_[0-9a-f]{12}$") ||
            !nomeFila.StartsWith("ad-homologacao-", StringComparison.Ordinal))
            throw new InvalidOperationException("Modo AWS Development exige banco e fila de homologacao isolados.");
    }
    else if (!builder.Environment.IsProduction())
    {
        throw new InvalidOperationException("Ambiente AWS desconhecido; nao executar.");
    }
}
else
{
    // Preserva o comportamento anterior do ElasticMQ.
    if (!Uri.TryCreate(sqsServiceUrl, UriKind.Absolute, out var endpointLocal) ||
        endpointLocal.Host is not ("localhost" or "127.0.0.1"))
        throw new InvalidOperationException("O modo ElasticMq aceita apenas endpoint SQS local.");
}
// MongoDB
builder.Services.AddSingleton<IMongoClient>(
    _ => new MongoClient(mongoConnectionString));

builder.Services.AddSingleton<IMongoDatabase>(
    provider => provider
        .GetRequiredService<IMongoClient>()
        .GetDatabase(mongoDatabaseName));

builder.Services.AddScoped<
    IOutboxNotificacaoRepository,
    OutboxNotificacaoRepository>();

// Local: ElasticMQ. AWS: credenciais pessoais validadas.
builder.Services.AddSingleton<IAmazonSQS>(_ =>
{
    if (sqsAws)
        return new AmazonSQSClient(
            global::AnaliseDocumental.Infrastructure.Seguranca.CredenciaisAwsHomologacao.ResolverSqs(sqsRegion, sqsQueueUrl),
            new AmazonSQSConfig
            {
                RegionEndpoint =
                    Amazon.RegionEndpoint.GetBySystemName(sqsRegion),
                IgnoreConfiguredEndpointUrls = true
            });

    return new AmazonSQSClient(
        new BasicAWSCredentials("local", "local"),
        new AmazonSQSConfig
        {
            ServiceURL = sqsServiceUrl,
            AuthenticationRegion = sqsRegion
        });
});
builder.Services.AddScoped<INotificacaoPublisher>(
    provider => new SqsNotificacaoPublisher(
        provider.GetRequiredService<IAmazonSQS>(),
        sqsQueueUrl));

// Application
builder.Services.AddScoped<OutboxPublisherService>();

// Processamento automatico
builder.Services.AddHostedService<OutboxPublisherWorker>();

await builder.Build().RunAsync();
