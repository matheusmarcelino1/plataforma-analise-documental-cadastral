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
var permitirHomologacaoAws = builder.Configuration.GetValue<bool>(
    "Notificacoes:Consumer:PermitirHomologacaoAws");

if (!PoliticaExecucaoConsumerAmbiente.Permite(
    desenvolvimento: builder.Environment.IsDevelopment(),
    producao: builder.Environment.IsProduction(),
    banco: databaseName,
    endpointSqs: sqsServiceUrl,
    fila: queueUrl,
    permitirIntegracaoLocal: builder.Configuration.GetValue<bool>(
        "Notificacoes:Consumer:PermitirIntegracaoLocal"),
    permitirIntegracaoE2e: builder.Configuration.GetValue<bool>(
        "Notificacoes:Consumer:PermitirIntegracaoE2e"),
    provedorEmail: builder.Configuration["Notificacoes:Email:Provedor"],
    permitirEnvioReal: builder.Configuration.GetValue<bool>(
        "Notificacoes:Email:PermitirEnvioReal"),
    conexaoMongo: mongoConnectionString,
    permitirAws: permitirAws,
    permitirHomologacaoAws: permitirHomologacaoAws,
    regiaoAws: region,
    contaAws: builder.Configuration["Sqs:AwsAccountId"],
    nomeFilaAws: builder.Configuration["Sqs:AwsQueueName"]))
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
            global::AnaliseDocumental.Infrastructure.Seguranca.CredenciaisAwsHomologacao.ResolverSqs(region, queueUrl),
            new AmazonSQSConfig
            {
                RegionEndpoint =
                    Amazon.RegionEndpoint.GetBySystemName(region),
                IgnoreConfiguredEndpointUrls = true
            })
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
            global::AnaliseDocumental.Infrastructure.Seguranca.CredenciaisAwsHomologacao.ResolverSes(regiaoSes, remetente),
            new AmazonSimpleEmailServiceV2Config
            {
                IgnoreConfiguredEndpointUrls = true,
                RegionEndpoint =
                    Amazon.RegionEndpoint.GetBySystemName(regiaoSes),

                // Evita novas tentativas automaticas do SDK.
                MaxErrorRetry = 0
            }));

    builder.Services.AddSingleton<IEmailNotificacaoSender>(
        sp => new EmailNotificacaoSesSender(
            sp.GetRequiredService<IAmazonSimpleEmailServiceV2>(),
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<ILogger<EmailNotificacaoSesSender>>(),
            Environment.GetEnvironmentVariable(
                "AD_AWS_PERSONAL_SES_EMAIL")));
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
