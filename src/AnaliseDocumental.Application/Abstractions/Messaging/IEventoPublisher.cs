namespace AnaliseDocumental.Application.Abstractions.Messaging;

public interface IEventoPublisher
{
    Task PublicarAsync<T>(
        string topico,
        string chave,
        T evento,
        CancellationToken cancellationToken = default);
}