using System.Text.Json;
using AnaliseDocumental.Application.Abstractions.Notificacoes;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Notificacoes.Events;

namespace AnaliseDocumental.Application.Notificacoes.Services;

public sealed class OutboxPublisherService
{
    private readonly IOutboxNotificacaoRepository _outboxRepository;
    private readonly INotificacaoPublisher _notificacaoPublisher;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OutboxPublisherService(
        IOutboxNotificacaoRepository outboxRepository,
        INotificacaoPublisher notificacaoPublisher)
    {
        _outboxRepository = outboxRepository ??
            throw new ArgumentNullException(nameof(outboxRepository));

        _notificacaoPublisher = notificacaoPublisher ??
            throw new ArgumentNullException(nameof(notificacaoPublisher));
    }

    public async Task<bool> ProcessarProximaAsync(
        CancellationToken cancellationToken = default)
    {
        var reservada = await _outboxRepository.ReservarProximaAsync(
            cancellationToken);

        if (reservada is null)
        {
            return false;
        }

        try
        {
            if (reservada.TipoEvento !=
                nameof(NotificacaoAnaliseConcluida))
            {
                throw new InvalidOperationException(
                    "Tipo de evento nao suportado.");
            }

            var notificacao =
                JsonSerializer.Deserialize<NotificacaoAnaliseConcluida>(
                    reservada.MensagemJson,
                    JsonOptions);

            if (notificacao is null)
            {
                throw new JsonException(
                    "Mensagem Outbox vazia ou invalida.");
            }

            if (notificacao.EventoId != reservada.EventoId ||
                notificacao.AnaliseId != reservada.AnaliseId)
            {
                throw new InvalidOperationException(
                    "Identificadores inconsistentes na Outbox.");
            }

            await _notificacaoPublisher.PublicarAsync(
                notificacao,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // A reserva expirara se o processamento for interrompido.
            throw;
        }
        catch (Exception exception)
        {
            await _outboxRepository.RegistrarFalhaAsync(
                reservada.Id,
                reservada.TokenReserva,
                reservada.Tentativas,
                exception.GetType().Name,
                cancellationToken);

            return false;
        }

        // Esta etapa fica fora do catch acima.
        // Se o SQS recebeu a mensagem, mas o MongoDB falhou,
        // nao podemos considerar a confirmacao bem-sucedida.
        await _outboxRepository.ConfirmarPublicacaoAsync(
            reservada.Id,
            reservada.TokenReserva,
            cancellationToken);

        return true;
    }
}
