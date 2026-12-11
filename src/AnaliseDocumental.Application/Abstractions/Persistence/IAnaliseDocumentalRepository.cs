using AnaliseDocumentalEntity =
    global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Application.Abstractions.Persistence;

public interface IAnaliseDocumentalRepository
{
    Task AdicionarAsync(
        AnaliseDocumentalEntity analise,
        CancellationToken cancellationToken = default);

    Task<AnaliseDocumentalEntity?> BuscarPorIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task AtualizarAsync(
        AnaliseDocumentalEntity analise,
        CancellationToken cancellationToken = default);
}