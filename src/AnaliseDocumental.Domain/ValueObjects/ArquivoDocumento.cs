using AnaliseDocumental.Domain.Exceptions;

namespace AnaliseDocumental.Domain.ValueObjects;

public sealed record ArquivoDocumento
{
    private static readonly string[] ContentTypesPermitidos =
    [
        "application/pdf",
        "image/jpeg",
        "image/png"
    ];

    public string NomeOriginal { get; }

    public string ChaveStorage { get; }

    public string ContentType { get; }

    public ArquivoDocumento(string nomeOriginal, string chaveStorage, string contentType)
    {
        if (string.IsNullOrWhiteSpace(nomeOriginal))
            throw new DomainException("Nome do arquivo é obrigatório.");

        if (string.IsNullOrWhiteSpace(chaveStorage))
            throw new DomainException("Chave do arquivo é obrigatória.");

        if (string.IsNullOrWhiteSpace(contentType))
            throw new DomainException("ContentType é obrigatório.");

        if (!ContentTypesPermitidos.Contains(contentType))
            throw new DomainException("Tipo de arquivo não permitido.");

        NomeOriginal = nomeOriginal.Trim();
        ChaveStorage = chaveStorage.Trim();
        ContentType = contentType.Trim().ToLowerInvariant();
    }
}