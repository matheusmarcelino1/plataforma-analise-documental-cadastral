namespace AnaliseDocumental.Notificacoes.Consumer.Processamento;

public enum SituacaoReservaEnvio
{
    Reservada = 1,
    JaConcluida = 2,
    EmProcessamento = 3,
    RequerConciliacao = 4,
    EncerradaIndeterminada = 5
}

public sealed record ResultadoReservaEnvio(
    SituacaoReservaEnvio Situacao,
    Guid? TokenReserva);

public interface IControleEnvioNotificacaoStore
{
    Task<ResultadoReservaEnvio> TentarReservarAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken);

    Task MarcarInicioEnvioAsync(
        Guid eventoId,
        Guid tokenReserva,
        CancellationToken cancellationToken);

    Task ConfirmarEnvioAsync(
        Guid eventoId,
        Guid tokenReserva,
        string? identificadorProvedor,
        CancellationToken cancellationToken);

    Task LiberarReservaAntesDoEnvioAsync(
        Guid eventoId,
        Guid tokenReserva,
        CancellationToken cancellationToken);
}
