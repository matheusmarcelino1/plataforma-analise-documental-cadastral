namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;

public sealed class ResultadoAnaliseDocument
{
    public string TipoDocumento { get; set; } = string.Empty;

    public bool? NomeCompativel { get; set; }

    public bool? CpfCompativel { get; set; }

    public int QualidadeDocumento { get; set; }

    public bool? DocumentoLegivel { get; set; }

    public List<string> InformacoesAusentes { get; set; } = [];

    public List<string> Inconsistencias { get; set; } = [];

    public string Resumo { get; set; } = string.Empty;

    public string Observacoes { get; set; } = string.Empty;
}