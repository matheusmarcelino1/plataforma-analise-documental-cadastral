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

var sqsServiceUrl =
    builder.Configuration["Sqs:ServiceUrl"]
    ?? throw new InvalidOperationException(
        "Sqs:ServiceUrl nao configurado.");

var sqsQueueUrl =
    builder.Configuration["Sqs:QueueUrl"]
    ?? throw new InvalidOperationException(
        "Sqs:QueueUrl nao configurado.");

var sqsRegion =
    builder.Configuration["Sqs:Region"]
    ?? throw new InvalidOperationException(
        "Sqs:Region nao configurado.");

// Este executavel usa credenciais ficticias apenas para
// o ElasticMQ local. Nao utilizar em producao.
if (!Uri.TryCreate(
        sqsServiceUrl,
        UriKind.Absolute,
        out var uri) ||
    uri.Host is not ("localhost" or "127.0.0.1"))
{
    throw new InvalidOperationException(
        "Este Worker aceita somente o emulador SQS local.");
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

// ElasticMQ / SQS
builder.Services.AddSingleton<IAmazonSQS>(
    _ => new AmazonSQSClient(
        new BasicAWSCredentials("local", "local"),
        new AmazonSQSConfig
        {
            ServiceURL = sqsServiceUrl,
            AuthenticationRegion = sqsRegion
        }));

builder.Services.AddScoped<INotificacaoPublisher>(
    provider => new SqsNotificacaoPublisher(
        provider.GetRequiredService<IAmazonSQS>(),
        sqsQueueUrl));

// Application
builder.Services.AddScoped<OutboxPublisherService>();

// Processamento automatico
builder.Services.AddHostedService<OutboxPublisherWorker>();

await builder.Build().RunAsync();
