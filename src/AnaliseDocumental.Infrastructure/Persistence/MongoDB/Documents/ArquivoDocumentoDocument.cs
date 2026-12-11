namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;

public sealed class ArquivoDocumentoDocument
{
    public string NomeOriginal { get; set; } = string.Empty;

    public string ChaveStorage { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;
}