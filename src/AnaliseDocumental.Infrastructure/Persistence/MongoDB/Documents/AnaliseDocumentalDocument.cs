using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;

public sealed class AnaliseDocumentalDocument
{
    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid Id { get; set; }

    public string NomeCompleto { get; set; } = string.Empty;

    public string Cpf { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public ArquivoDocumentoDocument Arquivo { get; set; } = new();

    public int Status { get; set; }

    public DateTime DataCriacao { get; set; }

    public DateTime? DataAtualizacao { get; set; }

    public string? TextoExtraido { get; set; }

    public double? ConfiancaOcr { get; set; }

    public DateTime? DataOcr { get; set; }

    public ResultadoAnaliseDocument? ResultadoAnalise { get; set; }

    public DateTime? DataAnaliseIa { get; set; }
}