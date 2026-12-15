using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SimpleEmailV2;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;
using AnaliseDocumental.Notificacoes.Consumer;
using MongoDB.Driver;

var builder = Host.CreateApplicationBuilder(args);

if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddSimpleConsole(options =>
    {
        options.IncludeScopes = true;
        options.SingleLine = true;
        options.TimestampFormat = "HH:mm:ss ";
    });
}

var mongoConnectionString =
    builder.Configuration["MongoDb:ConnectionString"]
    ?? throw new InvalidOperationException("Conexao MongoDB nao configurada.");

var databaseName =
    builder.Configuration["MongoDb:DatabaseName"]
    ?? throw new InvalidOperationException("Banco MongoDB nao configurado.");

var sqsServiceUrl =
    builder.Configuration["Sqs:ServiceUrl"]
    ?? throw new InvalidOperationException("Endpoint SQS nao configurado.");

var queueUrl =
    builder.Configuration["Sqs:QueueUrl"]
    ?? throw new InvalidOperationException("Fila SQS nao configurada.");

var region =
    builder.Configuration["Sqs:Region"]
    ?? throw new InvalidOperationException("Regiao SQS nao configurada.");

var permitirAws =
    builder.Configuration.GetValue<bool>(
        "Notificacoes:Consumer:PermitirIntegracaoAws");
if (!PoliticaExecucaoConsumerE2e.Permite(
    builder.Environment.IsDevelopment(),
    databaseName,
    sqsServiceUrl,
    queueUrl,
    builder.Configuration.GetValue<bool>(
        "Notificacoes:Consumer:PermitirIntegracaoE2e"),
    builder.Configuration["Notificacoes:Email:Provedor"],
    builder.Configuration.GetValue<bool>(
        "Notificacoes:Email:PermitirEnvioReal"),
    mongoConnectionString) &&
    !PoliticaExecucaoConsumer.Permite(
    builder.Environment.IsDevelopment(),
    databaseName,
    sqsServiceUrl,
    queueUrl,
    builder.Configuration.GetValue<bool>(
        "Notificacoes:Consumer:PermitirIntegracaoLocal"),
    builder.Configuration["Notificacoes:Email:Provedor"],
    builder.Configuration.GetValue<bool>(
        "Notificacoes:Email:PermitirEnvioReal"),
    permitirAws,
    builder.Environment.IsProduction(),
    region,
    builder.Configuration["Sqs:AwsAccountId"],
    builder.Configuration["Sqs:AwsQueueName"]))
{
    throw new InvalidOperationException(
        "Configuracao do Consumer nao autorizada para este ambiente.");
}



builder.Services.AddSingleton<IMongoClient>(
    _ => new MongoClient(mongoConnectionString));

builder.Services.AddSingleton<IMongoDatabase>(
    provider => provider.GetRequiredService<IMongoClient>()
        .GetDatabase(databaseName));

builder.Services.AddScoped<
    IAnaliseDocumentalRepository,
    AnaliseDocumentalRepository>();

builder.Services.AddSingleton<IAmazonSQS>(
    _ => permitirAws
        ? new AmazonSQSClient(
            Amazon.RegionEndpoint.GetBySystemName(region))
        : new AmazonSQSClient(
            new BasicAWSCredentials("local", "local"),
            new AmazonSQSConfig
            {
                ServiceURL = sqsServiceUrl,
                AuthenticationRegion = region
            }));

var provedorEmail = builder.Configuration[
    "Notificacoes:Email:Provedor"]?.Trim() ?? "Simulado";

if (string.Equals(
    provedorEmail,
    "Simulado",
    StringComparison.OrdinalIgnoreCase))
{
    if (builder.Configuration.GetValue<int>("Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos") != 0)
    {
        if (!EmailNotificacaoSimuladoAtrasoE2eSender.Permite(builder.Configuration, builder.Environment))
            throw new InvalidOperationException("Atraso de email simulado E2E solicitado fora do ambiente permitido.");

        builder.Services.AddSingleton<
            IEmailNotificacaoSender,
            EmailNotificacaoSimuladoAtrasoE2eSender>();
    }
    else
    {
        builder.Services.AddSingleton<
            IEmailNotificacaoSender,
            EmailNotificacaoSimuladoSender>();
    }
}
else if (string.Equals(
    provedorEmail,
    "SES",
    StringComparison.OrdinalIgnoreCase))
{
    var envioRealPermitido = builder.Configuration.GetValue<bool>(
        "Notificacoes:Email:PermitirEnvioReal");

    var regiaoSes = builder.Configuration[
        "Notificacoes:Email:Regiao"];

    var remetente = builder.Configuration[
        "Notificacoes:Email:Remetente"];

    if (!envioRealPermitido)
    {
        throw new InvalidOperationException(
            "Envio real pelo Amazon SES nao autorizado.");
    }

    if (string.IsNullOrWhiteSpace(regiaoSes) ||
        string.IsNullOrWhiteSpace(remetente))
    {
        throw new InvalidOperationException(
            "Configuracao do Amazon SES incompleta.");
    }

    builder.Services.AddSingleton<IAmazonSimpleEmailServiceV2>(
        _ => new AmazonSimpleEmailServiceV2Client(
            new AmazonSimpleEmailServiceV2Config
            {
                RegionEndpoint =
                    Amazon.RegionEndpoint.GetBySystemName(regiaoSes),

                // Evita novas tentativas automaticas do SDK.
                MaxErrorRetry = 0
            }));

    builder.Services.AddSingleton<
        IEmailNotificacaoSender,
        EmailNotificacaoSesSender>();
}
else
{
    throw new InvalidOperationException(
        $"Provedor de email desconhecido: {provedorEmail}");
}

builder.Services.AddScoped<
    INotificacaoConsumerStore,
    NotificacaoConsumerMongoStore>();

builder.Services.AddScoped<NotificacaoConsumerProcessor>();

builder.Services.AddScoped<
    IControleEnvioNotificacaoStore,
    ControleEnvioNotificacaoMongoStore>();

builder.Services.AddScoped<
    IRegistroPendenciaConciliacaoStore,
    RegistroPendenciaConciliacaoMongoStore>();

builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();
