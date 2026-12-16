using Amazon.Runtime;
using Amazon.S3;
using AnaliseDocumental.Application.Abstractions.Ia;
using AnaliseDocumental.Application.Abstractions.Messaging;
using AnaliseDocumental.Application.Abstractions.Ocr;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Abstractions.Storage;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.AnalisarDocumentoComIa;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.IniciarProcessamento;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.RegistrarResultadoOcr;
using AnaliseDocumental.Infrastructure.Ia.Ollama;
using AnaliseDocumental.Infrastructure.Messaging.Kafka;
using AnaliseDocumental.Infrastructure.Ocr.Paddle;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;
using AnaliseDocumental.Infrastructure.Storage.S3;
using AnaliseDocumental.Worker;
using Confluent.Kafka;
using MongoDB.Driver;

// Inicia normalmente o Worker ou, sob demanda,
// reprocessa uma única mensagem selecionada da DLQ.
//
// Uso:
// dotnet run --project .\src\AnaliseDocumental.Worker -- --reprocessar-dlq <GUID>

Guid? analiseParaReprocessar = null;

if (args.Length > 0)
{
    if (args.Length != 2 ||
        !string.Equals(
            args[0],
            "--reprocessar-dlq",
            StringComparison.OrdinalIgnoreCase) ||
        !Guid.TryParse(args[1], out var id))
    {
        throw new ArgumentException(
            "Uso: --reprocessar-dlq <GUID>");
    }

    analiseParaReprocessar = id;
}

var builder = Host.CreateApplicationBuilder(args);

// ======================================================
// MongoDB
// ======================================================

var mongoConnectionString =
    builder.Configuration["MongoDb:ConnectionString"]
    ?? throw new InvalidOperationException(
        "MongoDb:ConnectionString não configurado.");

var mongoDatabaseName =
    builder.Configuration["MongoDb:DatabaseName"]
    ?? throw new InvalidOperationException(
        "MongoDb:DatabaseName não configurado.");

// ======================================================
// MinIO / S3
// ======================================================

var storageProvider = builder.Configuration["S3:Provider"] ?? "Minio";
if (!string.Equals(storageProvider, "Minio", StringComparison.OrdinalIgnoreCase) &&
    !string.Equals(storageProvider, "Aws", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("S3:Provider deve ser Minio ou Aws.");
}

var storageBucketName = builder.Configuration["S3:BucketName"]
    ?? throw new InvalidOperationException("S3:BucketName nao configurado.");

var storageRegion = builder.Configuration["S3:Region"];
if (string.Equals(storageProvider, "Aws", StringComparison.OrdinalIgnoreCase) &&
    string.IsNullOrWhiteSpace(storageRegion))
{
    throw new InvalidOperationException("S3:Region e obrigatoria no modo Aws.");
}
var kafkaBootstrapServers =
    builder.Configuration["Kafka:BootstrapServers"]
    ?? throw new InvalidOperationException(
        "Kafka:BootstrapServers não configurado.");

// ======================================================
// PaddleOCR
// ======================================================

var paddleOcrBaseUrl =
    builder.Configuration["PaddleOcr:BaseUrl"]
    ?? throw new InvalidOperationException(
        "PaddleOcr:BaseUrl não configurado.");

// ======================================================
// Ollama
// ======================================================

var ollamaBaseUrl =
    builder.Configuration["Ollama:BaseUrl"]
    ?? throw new InvalidOperationException(
        "Ollama:BaseUrl não configurado.");

var ollamaModel =
    builder.Configuration["Ollama:Model"]
    ?? throw new InvalidOperationException(
        "Ollama:Model não configurado.");

// ======================================================
// MongoDB
// ======================================================

builder.Services.AddSingleton<IMongoClient>(
    _ => new MongoClient(mongoConnectionString));

builder.Services.AddSingleton(
    serviceProvider =>
    {
        var mongoClient = serviceProvider
            .GetRequiredService<IMongoClient>();

        return mongoClient.GetDatabase(mongoDatabaseName);
    });

builder.Services.AddScoped<
    IAnaliseDocumentalRepository,
    AnaliseDocumentalRepository>();

// ======================================================
// MinIO / S3
// ======================================================

builder.Services.AddSingleton<IAmazonS3>(_ =>
{
    if (string.Equals(storageProvider, "Aws", StringComparison.OrdinalIgnoreCase))
    {
        // Credenciais pessoais temporarias validadas pelo STS.
        return new AmazonS3Client(
            global::AnaliseDocumental.Infrastructure.Seguranca.CredenciaisAwsHomologacao.ResolverS3(storageRegion!, storageBucketName),
            new AmazonS3Config
            {
                RegionEndpoint =
                    Amazon.RegionEndpoint.GetBySystemName(storageRegion!),
                IgnoreConfiguredEndpointUrls = true
            });
    }

    var url = builder.Configuration["S3:ServiceUrl"]
        ?? throw new InvalidOperationException("S3:ServiceUrl nao configurado no modo Minio.");
    var accessKey = builder.Configuration["S3:AccessKey"]
        ?? throw new InvalidOperationException("S3:AccessKey nao configurado no modo Minio.");
    var secretKey = builder.Configuration["S3:SecretKey"]
        ?? throw new InvalidOperationException("S3:SecretKey nao configurado no modo Minio.");

    return new AmazonS3Client(
        new BasicAWSCredentials(accessKey, secretKey),
        new AmazonS3Config { ServiceURL = url, ForcePathStyle = true });
});
builder.Services.AddScoped<IArquivoStorage>(
    serviceProvider =>
    {
        var amazonS3 = serviceProvider
            .GetRequiredService<IAmazonS3>();

        return new S3ArquivoStorage(
            amazonS3,
            storageBucketName,
            string.Equals(
                storageProvider,
                "Aws",
                StringComparison.OrdinalIgnoreCase)
                ? global::AnaliseDocumental.Infrastructure.Seguranca.CredenciaisAwsHomologacao.ObterContaEsperada()
                : null);
    });

// ======================================================
// Kafka Producer / DLQ
// ======================================================

builder.Services.AddSingleton<IProducer<string, string>>(
    _ =>
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafkaBootstrapServers,
            EnableIdempotence = true
        };

        return new ProducerBuilder<string, string>(config).Build();
    });

builder.Services.AddSingleton<IEventoPublisher, KafkaEventoPublisher>();

// ======================================================
// PaddleOCR
// ======================================================

builder.Services.AddSingleton<IOcrService>(
    _ =>
    {
        var httpClient = new HttpClient
        {
            BaseAddress = new Uri(paddleOcrBaseUrl),
            Timeout = TimeSpan.FromMinutes(5)
        };

        return new PaddleOcrService(httpClient);
    });

// ======================================================
// Ollama / Llama 3
// ======================================================

builder.Services.AddSingleton<IAnaliseIaService>(
    _ =>
    {
        var httpClient = new HttpClient
        {
            BaseAddress = new Uri(ollamaBaseUrl),
            Timeout = TimeSpan.FromMinutes(5)
        };

        return new OllamaAnaliseIaService(
            httpClient, ollamaModel);
    });

// ======================================================
// Application Handlers
// ======================================================

builder.Services.AddScoped<IniciarProcessamentoHandler>();
builder.Services.AddScoped<RegistrarResultadoOcrHandler>();
builder.Services.AddScoped<AnalisarDocumentoComIaHandler>();

// ======================================================
// Modo normal OU reprocessamento manual da DLQ
// ======================================================

if (analiseParaReprocessar is Guid analiseId)
{
    // Não inicia um segundo consumidor da fila principal.
    builder.Services.AddHostedService<DlqReprocessador>(
        serviceProvider => new DlqReprocessador(
            serviceProvider.GetRequiredService<ILogger<DlqReprocessador>>(),
            serviceProvider.GetRequiredService<IConfiguration>(),
            serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            serviceProvider.GetRequiredService<IEventoPublisher>(),
            serviceProvider.GetRequiredService<IHostApplicationLifetime>(),
            analiseId));
}
else
{
    builder.Services.AddHostedService<DocumentoRecebidoWorker>();
}

builder.Services.AddScoped<IConclusaoComOutboxRepository, ConclusaoComOutboxRepository>();

var host = builder.Build();
await host.RunAsync();
