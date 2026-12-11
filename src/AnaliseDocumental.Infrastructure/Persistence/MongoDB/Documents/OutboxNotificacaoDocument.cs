using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;

public sealed class OutboxNotificacaoDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid EventoId { get; set; }

    [BsonGuidRepresentation(GuidRepresentation.Standard)]
    public Guid AnaliseId { get; set; }

    public string TipoEvento { get; set; } = string.Empty;

    public string MensagemJson { get; set; } = string.Empty;

    public DateTime DataCriacaoUtc { get; set; }

    public DateTime? DataPublicacaoUtc { get; set; }

    public int Tentativas { get; set; }

    public string? UltimoErro { get; set; }

    public DateTime? ReservadoAteUtc { get; set; }

    public string? TokenReserva { get; set; }

    public DateTime? ProximaTentativaUtc { get; set; }
}
