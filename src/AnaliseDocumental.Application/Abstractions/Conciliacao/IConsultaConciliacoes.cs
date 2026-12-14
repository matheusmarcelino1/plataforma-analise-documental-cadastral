namespace AnaliseDocumental.Application.Abstractions.Conciliacao;

public sealed record ConciliacaoPendenteDto(
    Guid EventoId,
    Guid AnaliseId,
    string Situacao,
    string? Origem,
    DateTime? DetectadaEmUtc);

public sealed record ConciliacaoEncerradaIndeterminadaDto(
    Guid EventoId,
    Guid AnaliseId,
    Guid DecisaoId,
    Guid RegistroEvidenciaId,
    string Resultado,
    string Responsavel,
    string Justificativa,
    DateTime EncerradaEmUtc);

public interface IConsultaConciliacoes
{
    Task<IReadOnlyList<ConciliacaoPendenteDto>>
        ListarPendentesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ConciliacaoEncerradaIndeterminadaDto>>
        ListarEncerradasIndeterminadasAsync(
            CancellationToken cancellationToken);

    Task<ConciliacaoEncerradaIndeterminadaDto?>
        ObterEncerradaIndeterminadaAsync(
            Guid eventoId,
            CancellationToken cancellationToken);
}
