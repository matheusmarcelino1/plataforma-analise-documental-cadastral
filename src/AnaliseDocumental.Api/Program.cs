using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using AnaliseDocumental.Application.Abstractions.Conciliacao;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Conciliacao;
using Amazon.Runtime;
using Amazon.S3;
using AnaliseDocumental.Application.Abstractions.Messaging;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Abstractions.Storage;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.CadastrarAnaliseDocumental;
using AnaliseDocumental.Infrastructure.Messaging.Kafka;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;
using AnaliseDocumental.Infrastructure.Storage.S3;
using Confluent.Kafka;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

// =========================
// Controllers / OpenAPI
// =========================

builder.Services.AddControllers();

// =========================
// Autenticacao JWT - ambiente local
// =========================


var jwtIssuer = builder.Configuration["Jwt:Issuer"];
var jwtAudience = builder.Configuration["Jwt:Audience"];
var jwtSigningKey = builder.Configuration["Jwt:SigningKey"];

if (string.IsNullOrWhiteSpace(jwtIssuer) ||
    string.IsNullOrWhiteSpace(jwtAudience) ||
    string.IsNullOrWhiteSpace(jwtSigningKey))
{
    throw new InvalidOperationException(
        "Configuracao JWT incompleta. Verifique os User Secrets.");
}

byte[] jwtKeyBytes;

try
{
    jwtKeyBytes = Convert.FromBase64String(jwtSigningKey);
}
catch (FormatException ex)
{
    throw new InvalidOperationException(
        "Jwt:SigningKey deve estar em Base64.", ex);
}

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "A chave JWT deve possuir pelo menos 32 bytes.");
}

builder.Services.AddAuthentication(
    JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey =
                    new SymmetricSecurityKey(jwtKeyBytes),

                RequireSignedTokens = true,
                RequireExpirationTime = true,
                ValidateLifetime = true,

                ValidAlgorithms = new[]
                {
                    SecurityAlgorithms.HmacSha256
                },

                ClockSkew = TimeSpan.FromSeconds(30)
            };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("OperadorConciliacao", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(
            "permission",
            "conciliacao:gerenciar");
    });
});
builder.Services.AddOpenApi();


// =========================
// MongoDB
// =========================

var mongoConnectionString =
    builder.Configuration["MongoDb:ConnectionString"]
    ?? throw new InvalidOperationException(
        "MongoDb:ConnectionString nÃ£o configurado.");

var mongoDatabaseName =
    builder.Configuration["MongoDb:DatabaseName"]
    ?? throw new InvalidOperationException(
        "MongoDb:DatabaseName nÃ£o configurado.");

builder.Services.AddSingleton<IMongoClient>(
    new MongoClient(mongoConnectionString));

builder.Services.AddSingleton(sp =>
{
    var mongoClient =
        sp.GetRequiredService<IMongoClient>();

    return mongoClient.GetDatabase(
        mongoDatabaseName);
});

builder.Services.AddScoped<
    IAnaliseDocumentalRepository,
    AnaliseDocumentalRepository>();


// =========================
// S3 / MinIO
// =========================

var storageProvider = builder.Configuration["Storage:Provider"] ?? "Minio";
if (!string.Equals(storageProvider, "Minio", StringComparison.OrdinalIgnoreCase) &&
    !string.Equals(storageProvider, "Aws", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Storage:Provider deve ser Minio ou Aws.");
}

var storageBucketName = builder.Configuration["Storage:BucketName"]
    ?? throw new InvalidOperationException("Storage:BucketName nao configurado.");

var storageRegion = builder.Configuration["Storage:Region"];
if (string.Equals(storageProvider, "Aws", StringComparison.OrdinalIgnoreCase) &&
    string.IsNullOrWhiteSpace(storageRegion))
{
    throw new InvalidOperationException("Storage:Region e obrigatoria no modo Aws.");
}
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

    var url = builder.Configuration["Storage:ServiceUrl"]
        ?? throw new InvalidOperationException("Storage:ServiceUrl nao configurado no modo Minio.");
    var accessKey = builder.Configuration["Storage:AccessKey"]
        ?? throw new InvalidOperationException("Storage:AccessKey nao configurado no modo Minio.");
    var secretKey = builder.Configuration["Storage:SecretKey"]
        ?? throw new InvalidOperationException("Storage:SecretKey nao configurado no modo Minio.");

    return new AmazonS3Client(
        new BasicAWSCredentials(accessKey, secretKey),
        new AmazonS3Config { ServiceURL = url, ForcePathStyle = true });
});
builder.Services.AddSingleton<IArquivoStorage>(sp =>
{
    var s3 =
        sp.GetRequiredService<IAmazonS3>();

    return new S3ArquivoStorage(
            s3,
            storageBucketName,
            string.Equals(
                storageProvider,
                "Aws",
                StringComparison.OrdinalIgnoreCase)
                ? global::AnaliseDocumental.Infrastructure.Seguranca.CredenciaisAwsHomologacao.ObterContaEsperada()
                : null);
});


// =========================
// Kafka
// =========================

var kafkaBootstrapServers =
    builder.Configuration["Kafka:BootstrapServers"]
    ?? throw new InvalidOperationException(
        "Kafka:BootstrapServers nÃ£o configurado.");

var documentoRecebidoTopic =
    builder.Configuration["Kafka:DocumentoRecebidoTopic"]
    ?? throw new InvalidOperationException(
        "Kafka:DocumentoRecebidoTopic nÃ£o configurado.");

builder.Services.AddSingleton<
    IProducer<string, string>>(_ =>
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafkaBootstrapServers
        };

        return new ProducerBuilder<string, string>(
            config)
            .Build();
    });

builder.Services.AddSingleton<
    IEventoPublisher,
    KafkaEventoPublisher>();


// =========================
// Application
// =========================

builder.Services.AddScoped(sp =>
{
    return new CadastrarAnaliseDocumentalHandler(
        sp.GetRequiredService<IArquivoStorage>(),
        sp.GetRequiredService<IAnaliseDocumentalRepository>(),
        sp.GetRequiredService<IEventoPublisher>(),
        documentoRecebidoTopic);
});


// =========================
// Pipeline HTTP
// =========================

// =========================
// Consulta administrativa de conciliacoes
// Ambiente local de testes
// =========================

var bancoConciliacao =
    builder.Configuration["Conciliacao:DatabaseName"];

if (string.IsNullOrWhiteSpace(bancoConciliacao))
{
    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            "Conciliacao:DatabaseName obrigatorio fora de Development.");
    }

    // Compatibilidade com o ambiente local existente.
    bancoConciliacao = "analise_documental_consumo_teste";
}

builder.Services.AddScoped<IConsultaConciliacoes>(sp =>
{
    var mongoClient = sp.GetRequiredService<IMongoClient>();

    var database = mongoClient.GetDatabase(bancoConciliacao);

    return new ConsultaConciliacoesMongo(
        database,
        "controle_envio_notificacoes_teste");
});

// =========================
// Operacoes administrativas de conciliacao
// Exclusivas do ambiente local de testes
// =========================

builder.Services.AddScoped<IRegistroEvidenciaConciliacaoStore>(sp =>
{
    var mongoClient = sp.GetRequiredService<IMongoClient>();

    var database = mongoClient.GetDatabase(bancoConciliacao);

    return new RegistroEvidenciaConciliacaoMongoStore(database);
});

builder.Services.AddScoped<IEncerramentoConciliacaoStore>(sp =>
{
    var mongoClient = sp.GetRequiredService<IMongoClient>();

    var database = mongoClient.GetDatabase(bancoConciliacao);

    return new EncerramentoConciliacaoMongoStore(database);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
