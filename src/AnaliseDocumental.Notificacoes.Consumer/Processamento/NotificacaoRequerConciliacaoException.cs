namespace AnaliseDocumental.Notificacoes.Consumer.Processamento;

public sealed class NotificacaoRequerConciliacaoException
    : InvalidOperationException
{
    public Guid EventoId { get; }
    public Guid AnaliseId { get; }

    public NotificacaoRequerConciliacaoException(
        Guid eventoId,
        Guid analiseId)
        : base(
            $"Envio anterior com resultado incerto. Requer conciliacao. EventoId={eventoId:D}.")
    {
        EventoId = eventoId;
        AnaliseId = analiseId;
    }
}
