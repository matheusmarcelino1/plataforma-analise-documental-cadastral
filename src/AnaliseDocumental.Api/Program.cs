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

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "A autenticacao JWT local e permitida apenas em Development. " +
        "Configure um provedor de identidade para outros ambientes.");
}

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

var storageServiceUrl =
    builder.Configuration["Storage:ServiceUrl"]
    ?? throw new InvalidOperationException(
        "Storage:ServiceUrl nÃ£o configurado.");

var storageAccessKey =
    builder.Configuration["Storage:AccessKey"]
    ?? throw new InvalidOperationException(
        "Storage:AccessKey nÃ£o configurado.");

var storageSecretKey =
    builder.Configuration["Storage:SecretKey"]
    ?? throw new InvalidOperationException(
        "Storage:SecretKey nÃ£o configurado.");

var storageBucketName =
    builder.Configuration["Storage:BucketName"]
    ?? throw new InvalidOperationException(
        "Storage:BucketName nÃ£o configurado.");

builder.Services.AddSingleton<IAmazonS3>(_ =>
{
    var credentials =
        new BasicAWSCredentials(
            storageAccessKey,
            storageSecretKey);

    var config = new AmazonS3Config
    {
        ServiceURL = storageServiceUrl,
        ForcePathStyle = true
    };

    return new AmazonS3Client(
        credentials,
        config);
});

builder.Services.AddSingleton<IArquivoStorage>(sp =>
{
    var s3 =
        sp.GetRequiredService<IAmazonS3>();

    return new S3ArquivoStorage(
        s3,
        storageBucketName);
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

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddScoped<IConsultaConciliacoes>(sp =>
    {
        var mongoClient = sp.GetRequiredService<IMongoClient>();

        var database = mongoClient.GetDatabase(
            "analise_documental_consumo_teste");

        return new ConsultaConciliacoesMongo(
            database,
            "controle_envio_notificacoes_teste");
    });
}

// =========================
// Operacoes administrativas de conciliacao
// Exclusivas do ambiente local de testes
// =========================

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddScoped<IRegistroEvidenciaConciliacaoStore>(sp =>
    {
        var mongoClient = sp.GetRequiredService<IMongoClient>();

        var database = mongoClient.GetDatabase(
            "analise_documental_consumo_teste");

        return new RegistroEvidenciaConciliacaoMongoStore(database);
    });

    builder.Services.AddScoped<IEncerramentoConciliacaoStore>(sp =>
    {
        var mongoClient = sp.GetRequiredService<IMongoClient>();

        var database = mongoClient.GetDatabase(
            "analise_documental_consumo_teste");

        return new EncerramentoConciliacaoMongoStore(database);
    });
}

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
