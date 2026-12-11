using AnaliseDocumental.Domain.Enums;

namespace AnaliseDocumental.Domain.ValueObjects;

public sealed record ResultadoAnalise
{
    public string TipoDocumento { get; }

    public bool? NomeCompativel { get; }

    public bool? CpfCompativel { get; }

    public NivelQualidadeDocumento QualidadeDocumento { get; }

    public bool? DocumentoLegivel { get; }

    public IReadOnlyCollection<string> InformacoesAusentes { get; }

    public IReadOnlyCollection<string> Inconsistencias { get; }

    public string Resumo { get; }

    public string Observacoes { get; }

    public ResultadoAnalise(
        string tipoDocumento,
        bool? nomeCompativel,
        bool? cpfCompativel,
        string resumo,
        string observacoes,
        NivelQualidadeDocumento qualidadeDocumento =
            NivelQualidadeDocumento.Indeterminada,
        bool? documentoLegivel = null,
        IEnumerable<string>? informacoesAusentes = null,
        IEnumerable<string>? inconsistencias = null)
    {
        if (string.IsNullOrWhiteSpace(tipoDocumento))
        {
            throw new ArgumentException(
                "O tipo do documento é obrigatório.",
                nameof(tipoDocumento));
        }

        if (string.IsNullOrWhiteSpace(resumo))
        {
            throw new ArgumentException(
                "O resumo da análise é obrigatório.",
                nameof(resumo));
        }

        TipoDocumento =
            tipoDocumento.Trim();

        NomeCompativel =
            nomeCompativel;

        CpfCompativel =
            cpfCompativel;

        QualidadeDocumento =
            qualidadeDocumento;

        DocumentoLegivel =
            documentoLegivel;

        InformacoesAusentes =
            NormalizarLista(
                informacoesAusentes);

        Inconsistencias =
            NormalizarLista(
                inconsistencias);

        Resumo =
            resumo.Trim();

        Observacoes =
            observacoes?.Trim()
            ?? string.Empty;
    }

    private static IReadOnlyCollection<string> NormalizarLista(
        IEnumerable<string>? valores)
    {
        if (valores is null)
        {
            return Array.Empty<string>();
        }

        return valores
            .Where(x =>
                !string.IsNullOrWhiteSpace(x))
            .Select(x =>
                x.Trim())
            .Distinct(
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}