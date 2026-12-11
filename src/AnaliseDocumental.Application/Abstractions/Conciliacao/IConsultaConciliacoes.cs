namespace AnaliseDocumental.Application.Abstractions.Conciliacao;

public sealed record ConciliacaoPendenteDto(
    Guid EventoId,
    Guid AnaliseId,
    string Situacao,
    string? Origem,
    DateTime? DetectadaEmUtc);

public interface IConsultaConciliacoes
{
    Task<IReadOnlyList<ConciliacaoPendenteDto>>
        ListarPendentesAsync(CancellationToken cancellationToken);
}
