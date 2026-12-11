using AnaliseDocumentalEntity =
    global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Application.Abstractions.Persistence;

public interface IConclusaoComOutboxRepository
{
    Task SalvarConclusaoAsync(
        AnaliseDocumentalEntity analise,
        CancellationToken cancellationToken = default);
}
