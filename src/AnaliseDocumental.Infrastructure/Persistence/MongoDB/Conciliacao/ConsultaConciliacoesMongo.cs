using AnaliseDocumental.Application.Abstractions.Conciliacao;
using MongoDB.Bson;
using MongoDB.Driver;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Conciliacao;

public sealed class ConsultaConciliacoesMongo : IConsultaConciliacoes
{
    private readonly IMongoCollection<BsonDocument> _colecao;

    public ConsultaConciliacoesMongo(
        IMongoDatabase database,
        string nomeColecao)
    {
        ArgumentNullException.ThrowIfNull(database);

        if (string.IsNullOrWhiteSpace(nomeColecao))
        {
            throw new ArgumentException(
                "Nome da colecao nao configurado.",
                nameof(nomeColecao));
        }

        _colecao = database.GetCollection<BsonDocument>(
            nomeColecao);
    }

    public async Task<IReadOnlyList<ConciliacaoPendenteDto>>
        ListarPendentesAsync(CancellationToken cancellationToken)
    {
        var filtros = Builders<BsonDocument>.Filter;

        var agora = DateTime.UtcNow;

        var filtro = filtros.And(
            filtros.Eq("Estado", "EnvioIniciado"),
            filtros.Or(
                filtros.Eq(
                    "Conciliacao.Situacao",
                    "Pendente"),
                filtros.And(
                    filtros.Exists(
                        "Conciliacao.Situacao",
                        false),
                    filtros.Lte(
                        "ReservaExpiraEmUtc",
                        agora)
                )
            )
        );

        var documentos = await _colecao
            .Find(filtro)
            .Sort(
                Builders<BsonDocument>.Sort
                    .Ascending("ReservaExpiraEmUtc"))
            .Limit(100)
            .ToListAsync(cancellationToken);

        return documentos
            .Select(Converter)
            .ToList();
    }

    private static ConciliacaoPendenteDto Converter(
        BsonDocument documento)
    {
        var eventoId = Guid.Parse(
            documento["_id"].AsString);

        var analiseId = Guid.Parse(
            documento["AnaliseId"].AsString);

        BsonDocument? conciliacao = null;

        if (documento.TryGetValue(
                "Conciliacao", out var valor) &&
            valor.IsBsonDocument)
        {
            conciliacao = valor.AsBsonDocument;
        }

        return new ConciliacaoPendenteDto(
            EventoId: eventoId,
            AnaliseId: analiseId,
            Situacao: LerTexto(conciliacao, "Situacao")
                ?? "NaoRegistrada",
            Origem: LerTexto(conciliacao, "Origem"),
            DetectadaEmUtc: LerData(
                conciliacao,
                "DetectadaEmUtc")
        );
    }

    private static string? LerTexto(
        BsonDocument? documento,
        string campo)
    {
        if (documento is null ||
            !documento.TryGetValue(campo, out var valor) ||
            !valor.IsString)
        {
            return null;
        }

        return valor.AsString;
    }

    private static DateTime? LerData(
        BsonDocument? documento,
        string campo)
    {
        if (documento is null ||
            !documento.TryGetValue(campo, out var valor) ||
            valor.BsonType != BsonType.DateTime)
        {
            return null;
        }

        return valor.AsBsonDateTime.ToUniversalTime();
    }
}
