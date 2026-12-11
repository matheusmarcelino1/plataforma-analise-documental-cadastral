using AnaliseDocumental.Application.Notificacoes.Events;

namespace AnaliseDocumental.Application.Abstractions.Notificacoes;

public interface INotificacaoPublisher
{
    Task PublicarAsync(
        NotificacaoAnaliseConcluida notificacao,
        CancellationToken cancellationToken = default);
}
