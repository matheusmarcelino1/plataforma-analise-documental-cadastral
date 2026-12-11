using MongoDB.Bson;
using MongoDB.Driver;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Conciliacao;

public interface IRegistroEvidenciaConciliacaoStore
{
    Task<bool> RegistrarAsync(
        Guid eventoId,
        Guid analiseId,
        Guid registroId,
        string responsavel,
        string descricao,
        string referenciaEvidencia,
        CancellationToken cancellationToken);
}

public sealed class RegistroEvidenciaConciliacaoMongoStore
    : IRegistroEvidenciaConciliacaoStore
{
    private readonly IMongoCollection<BsonDocument> _colecao;

    public RegistroEvidenciaConciliacaoMongoStore(
        IMongoDatabase database)
    {
        _colecao = database.GetCollection<BsonDocument>(
            "controle_envio_notificacoes_teste");
    }

    public async Task<bool> RegistrarAsync(
        Guid eventoId,
        Guid analiseId,
        Guid registroId,
        string responsavel,
        string descricao,
        string referenciaEvidencia,
        CancellationToken cancellationToken)
    {
        if (eventoId == Guid.Empty ||
            analiseId == Guid.Empty ||
            registroId == Guid.Empty)
        {
            throw new ArgumentException(
                "Identificadores invalidos.");
        }

        if (string.IsNullOrWhiteSpace(responsavel) ||
            string.IsNullOrWhiteSpace(descricao) ||
            string.IsNullOrWhiteSpace(referenciaEvidencia))
        {
            throw new ArgumentException(
                "Responsavel, descricao e referencia sao obrigatorios.");
        }

        responsavel = responsavel.Trim();
        descricao = descricao.Trim();
        referenciaEvidencia = referenciaEvidencia.Trim();

        if (responsavel.Length > 120 ||
            descricao.Length > 500 ||
            referenciaEvidencia.Length > 300)
        {
            throw new ArgumentException(
                "Um dos campos excede o limite permitido.");
        }

        var filtros = Builders<BsonDocument>.Filter;

        var filtroBase = filtros.And(
            filtros.Eq("_id", eventoId.ToString("D")),
            filtros.Eq("AnaliseId", analiseId.ToString("D")),
            filtros.Eq("Estado", "EnvioIniciado"),
            filtros.Eq("Conciliacao.Situacao", "Pendente"));

        var filtroAtualizacao = filtros.And(
            filtroBase,
            filtros.Ne(
                "Conciliacao.Historico.RegistroId",
                registroId.ToString("D")));

        var agora = DateTime.UtcNow;

        var evidencia = new BsonDocument
        {
            { "RegistroId", registroId.ToString("D") },
            { "Tipo", "EvidenciaRegistrada" },
            { "Responsavel", responsavel },
            { "Descricao", descricao },
            { "ReferenciaEvidencia", referenciaEvidencia },
            { "DataUtc", agora }
        };

        var atualizacao = Builders<BsonDocument>.Update
            .Push("Conciliacao.Historico", evidencia)
            .Set("Conciliacao.UltimaAtualizacaoUtc", agora);

        var resultado = await _colecao.UpdateOneAsync(
            filtroAtualizacao,
            atualizacao,
            cancellationToken: cancellationToken);

        if (resultado.ModifiedCount == 1)
        {
            return true;
        }

        var filtroDuplicidade = filtros.And(
            filtroBase,
            filtros.Eq(
                "Conciliacao.Historico.RegistroId",
                registroId.ToString("D")));

        var documentoExistente = await _colecao
            .Find(filtroDuplicidade)
            .FirstOrDefaultAsync(cancellationToken);

        if (documentoExistente is not null)
        {
            var historico = documentoExistente["Conciliacao"]
                .AsBsonDocument["Historico"].AsBsonArray;

            foreach (var item in historico)
            {
                if (!item.IsBsonDocument)
                    continue;

                var anterior = item.AsBsonDocument;

                if (anterior.GetValue("RegistroId", "").AsString !=
                    registroId.ToString("D"))
                {
                    continue;
                }

                var mesmosDados =
                    anterior.GetValue("Responsavel", "").AsString == responsavel &&
                    anterior.GetValue("Descricao", "").AsString == descricao &&
                    anterior.GetValue("ReferenciaEvidencia", "").AsString ==
                        referenciaEvidencia;

                if (!mesmosDados)
                {
                    throw new InvalidOperationException(
                        "RegistroId ja utilizado para evidencia com dados diferentes.");
                }

                return false;
            }
        }

        throw new InvalidOperationException(
            "Conciliacao inexistente, nao pendente ou " +
            "com estado de envio incompatível.");
    }
}
