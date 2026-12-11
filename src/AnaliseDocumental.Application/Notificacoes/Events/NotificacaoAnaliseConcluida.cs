namespace AnaliseDocumental.Application.Notificacoes.Events;

public sealed record NotificacaoAnaliseConcluida(
    Guid EventoId,
    Guid AnaliseId,
    DateTime DataConclusaoUtc
);
