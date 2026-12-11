using System.Text.Json;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Application.Notificacoes.Events;
using AnaliseDocumental.Infrastructure.Messaging.Sqs;

const string endpoint = "http://127.0.0.1:9324";

const string queueUrl =
    "http://localhost:9324/000000000000/analise-documental-notificacoes";

var credentials = new BasicAWSCredentials(
    "local",
    "local");

var config = new AmazonSQSConfig
{
    ServiceURL = endpoint,
    AuthenticationRegion = "us-east-1"
};

using var sqs = new AmazonSQSClient(
    credentials,
    config);

var publisher = new SqsNotificacaoPublisher(
    sqs,
    queueUrl);

var notificacao = new NotificacaoAnaliseConcluida(
    Guid.NewGuid(),
    Guid.NewGuid(),
    DateTime.UtcNow);

Console.WriteLine("Publicando notificacao no SQS...");

await publisher.PublicarAsync(notificacao);

Console.WriteLine(
    $"Publicacao concluida. EventoId: {notificacao.EventoId}");

var opcoesJson = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
};

var encontrada = false;

for (var tentativa = 1; tentativa <= 5 && !encontrada; tentativa++)
{
    var resposta = await sqs.ReceiveMessageAsync(
        new ReceiveMessageRequest
        {
            QueueUrl = queueUrl,
            MaxNumberOfMessages = 10,
            WaitTimeSeconds = 2
        });

    foreach (var mensagem in resposta.Messages ?? new List<Message>())
    {
        var recebida =
            JsonSerializer.Deserialize<NotificacaoAnaliseConcluida>(
                mensagem.Body,
                opcoesJson);

        if (recebida?.EventoId != notificacao.EventoId)
        {
            continue;
        }

        if (recebida.AnaliseId != notificacao.AnaliseId)
        {
            throw new InvalidOperationException(
                "AnaliseId recebido diferente do publicado.");
        }

        Console.WriteLine("Mensagem recebida com sucesso!");
        Console.WriteLine($"MessageId: {mensagem.MessageId}");
        Console.WriteLine($"JSON: {mensagem.Body}");

        await sqs.DeleteMessageAsync(
            new DeleteMessageRequest
            {
                QueueUrl = queueUrl,
                ReceiptHandle = mensagem.ReceiptHandle
            });

        Console.WriteLine("Mensagem confirmada e removida da fila.");

        encontrada = true;
        break;
    }
}

if (!encontrada)
{
    throw new InvalidOperationException(
        "A mensagem publicada nao foi encontrada na fila.");
}

Console.WriteLine("TESTE DE INTEGRACAO SQS APROVADO!");
