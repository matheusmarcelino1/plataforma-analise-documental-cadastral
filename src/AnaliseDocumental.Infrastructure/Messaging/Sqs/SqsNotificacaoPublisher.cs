using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Application.Abstractions.Notificacoes;
using AnaliseDocumental.Application.Notificacoes.Events;

namespace AnaliseDocumental.Infrastructure.Messaging.Sqs;

public sealed class SqsNotificacaoPublisher
    : INotificacaoPublisher
{
    private readonly IAmazonSQS _sqs;
    private readonly string _queueUrl;

    private static readonly JsonSerializerOptions JsonOptions =
        new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

    public SqsNotificacaoPublisher(
        IAmazonSQS sqs,
        string queueUrl)
    {
        _sqs = sqs
            ?? throw new ArgumentNullException(nameof(sqs));

        _queueUrl = string.IsNullOrWhiteSpace(queueUrl)
            ? throw new ArgumentException(
                "A URL da fila SQS é obrigatória.",
                nameof(queueUrl))
            : queueUrl;
    }

    public async Task PublicarAsync(
        NotificacaoAnaliseConcluida notificacao,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        if (notificacao.EventoId == Guid.Empty)
        {
            throw new ArgumentException(
                "O identificador do evento é obrigatório.",
                nameof(notificacao));
        }

        if (notificacao.AnaliseId == Guid.Empty)
        {
            throw new ArgumentException(
                "O identificador da análise é obrigatório.",
                nameof(notificacao));
        }

        var mensagemJson =
            JsonSerializer.Serialize(
                notificacao,
                JsonOptions);

        var request =
            new SendMessageRequest
            {
                QueueUrl = _queueUrl,
                MessageBody = mensagemJson
            };

        var response =
            await _sqs.SendMessageAsync(
                request,
                cancellationToken);

        if (string.IsNullOrWhiteSpace(response.MessageId))
        {
            throw new InvalidOperationException(
                "O SQS não retornou um identificador para a mensagem.");
        }
    }
}
