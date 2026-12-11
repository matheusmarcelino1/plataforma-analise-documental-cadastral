using AnaliseDocumental.Domain.Enums;

namespace AnaliseDocumental.Application.Abstractions.Ia;

public sealed record ResultadoAnaliseIa(
    string TipoDocumento,
    bool? NomeCompativel,
    bool? CpfCompativel,
    string Resumo,
    string Observacoes,
    NivelQualidadeDocumento QualidadeDocumento =
        NivelQualidadeDocumento.Indeterminada,
    bool? DocumentoLegivel = null,
    IReadOnlyCollection<string>? InformacoesAusentes = null,
    IReadOnlyCollection<string>? Inconsistencias = null,
    string? NomeEncontrado = null,
    string? CpfEncontrado = null
);