namespace AnaliseDocumental.Application.Abstractions.Persistence;

public sealed record OutboxNotificacaoReservada(
    string Id,
    string TokenReserva,
    string TipoEvento,
    string MensagemJson,
    Guid EventoId,
    Guid AnaliseId,
    int Tentativas);

public interface IOutboxNotificacaoRepository
{
    Task<OutboxNotificacaoReservada?> ReservarProximaAsync(
        CancellationToken cancellationToken = default);

    Task ConfirmarPublicacaoAsync(
        string id,
        string tokenReserva,
        CancellationToken cancellationToken = default);

    Task RegistrarFalhaAsync(
        string id,
        string tokenReserva,
        int tentativas,
        string tipoErro,
        CancellationToken cancellationToken = default);
}
