using MongoDB.Bson;
using MongoDB.Driver;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Conciliacao;

public interface IEncerramentoConciliacaoStore
{
    Task<bool> EncerrarAsync(
        Guid eventoId,
        Guid analiseId,
        Guid decisaoId,
        Guid registroEvidenciaId,
        string responsavel,
        string resultado,
        string justificativa,
        CancellationToken cancellationToken);
}

public sealed class EncerramentoConciliacaoMongoStore
    : IEncerramentoConciliacaoStore
{
    private readonly IMongoCollection<BsonDocument> _colecao;

    public EncerramentoConciliacaoMongoStore(IMongoDatabase database)
    {
        _colecao = database.GetCollection<BsonDocument>(
            "controle_envio_notificacoes_teste");
    }

    public async Task<bool> EncerrarAsync(
        Guid eventoId,
        Guid analiseId,
        Guid decisaoId,
        Guid registroEvidenciaId,
        string responsavel,
        string resultado,
        string justificativa,
        CancellationToken cancellationToken)
    {
        if (eventoId == Guid.Empty ||
            analiseId == Guid.Empty ||
            decisaoId == Guid.Empty ||
            registroEvidenciaId == Guid.Empty)
        {
            throw new ArgumentException("Identificadores invalidos.");
        }

        if (string.IsNullOrWhiteSpace(responsavel) ||
            string.IsNullOrWhiteSpace(justificativa))
        {
            throw new ArgumentException(
                "Responsavel e justificativa sao obrigatorios.");
        }

        responsavel = responsavel.Trim();
        justificativa = justificativa.Trim();

        if (responsavel.Length > 120 || justificativa.Length > 1000)
        {
            throw new ArgumentException("Campo excede o limite permitido.");
        }

        if (resultado is not ("EnvioComprovado" or "ResultadoIndeterminado"))
        {
            throw new ArgumentException(
                "Resultado de conciliacao invalido.");
        }

        var eventoTexto = eventoId.ToString("D");
        var analiseTexto = analiseId.ToString("D");
        var decisaoTexto = decisaoId.ToString("D");
        var evidenciaTexto = registroEvidenciaId.ToString("D");

        var filtros = Builders<BsonDocument>.Filter;

        var filtroEvidencia = new BsonDocumentFilterDefinition<BsonDocument>(
            new BsonDocument(
                "Conciliacao.Historico",
                new BsonDocument(
                    "$elemMatch",
                    new BsonDocument
                    {
                        { "RegistroId", evidenciaTexto },
                        { "Tipo", "EvidenciaRegistrada" }
                    })));

        var filtro = filtros.And(
            filtros.Eq("_id", eventoTexto),
            filtros.Eq("AnaliseId", analiseTexto),
            filtros.Eq("Estado", "EnvioIniciado"),
            filtros.Eq("Conciliacao.Situacao", "Pendente"),
            filtroEvidencia);

        var agora = DateTime.UtcNow;

        var encerramento = new BsonDocument
        {
            { "DecisaoId", decisaoTexto },
            { "RegistroEvidenciaId", evidenciaTexto },
            { "Responsavel", responsavel },
            { "Resultado", resultado },
            { "Justificativa", justificativa },
            { "DataUtc", agora }
        };

        var entradaHistorico = new BsonDocument
        {
            { "RegistroId", decisaoTexto },
            { "Tipo", "ConciliacaoEncerrada" },
            { "Responsavel", responsavel },
            { "Resultado", resultado },
            { "Justificativa", justificativa },
            { "RegistroEvidenciaId", evidenciaTexto },
            { "DataUtc", agora }
        };

        var atualizacao = Builders<BsonDocument>.Update
            .Set("Conciliacao.Situacao", "Encerrada")
            .Set("Conciliacao.Encerramento", encerramento)
            .Set("Conciliacao.UltimaAtualizacaoUtc", agora)
            .Push("Conciliacao.Historico", entradaHistorico);

        var resposta = await _colecao.UpdateOneAsync(
            filtro,
            atualizacao,
            cancellationToken: cancellationToken);

        if (resposta.ModifiedCount == 1)
        {
            return true;
        }

        // Verifica se a mesma decisao ja foi aplicada.
        var existente = await _colecao
            .Find(filtros.And(
                filtros.Eq("_id", eventoTexto),
                filtros.Eq("AnaliseId", analiseTexto)))
            .FirstOrDefaultAsync(cancellationToken);

        if (existente is not null &&
            existente.GetValue("Estado", "").AsString == "EnvioIniciado" &&
            existente.Contains("Conciliacao") &&
            existente["Conciliacao"].IsBsonDocument)
        {
            var conciliacao = existente["Conciliacao"].AsBsonDocument;

            if (conciliacao.GetValue("Situacao", "").AsString == "Encerrada" &&
                conciliacao.Contains("Encerramento"))
            {
                var anterior = conciliacao["Encerramento"].AsBsonDocument;

                if (anterior.GetValue("DecisaoId", "").AsString ==
                    decisaoTexto)
                {
                    var mesmosDados =
                        anterior.GetValue("RegistroEvidenciaId", "").AsString ==
                            evidenciaTexto &&
                        anterior.GetValue("Responsavel", "").AsString ==
                            responsavel &&
                        anterior.GetValue("Resultado", "").AsString ==
                            resultado &&
                        anterior.GetValue("Justificativa", "").AsString ==
                            justificativa;

                    if (mesmosDados)
                    {
                        return false;
                    }

                    throw new InvalidOperationException(
                        "DecisaoId reutilizado com dados diferentes.");
                }
            }
        }

        throw new InvalidOperationException(
            "Conciliacao nao pode ser encerrada: " +
            "estado invalido, evidencia inexistente " +
            "ou decisao anterior conflitante.");
    }
}
