using MongoDB.Bson;
using MongoDB.Driver;

namespace AnaliseDocumental.Notificacoes.Consumer.Processamento;

public interface IRegistroPendenciaConciliacaoStore
{
    Task<bool> RegistrarAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken);
}

public sealed class RegistroPendenciaConciliacaoMongoStore
    : IRegistroPendenciaConciliacaoStore
{
    private readonly IMongoCollection<BsonDocument> _colecao;

    public RegistroPendenciaConciliacaoMongoStore(
        IMongoDatabase database)
    {
        _colecao = database.GetCollection<BsonDocument>(
            "controle_envio_notificacoes_teste");
    }

    public async Task<bool> RegistrarAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken)
    {
        if (eventoId == Guid.Empty || analiseId == Guid.Empty)
        {
            throw new ArgumentException(
                "Identificadores de conciliacao invalidos.");
        }

        var agora = DateTime.UtcNow;
        var filtros = Builders<BsonDocument>.Filter;
        var eventoIdTexto = eventoId.ToString("D");

        var filtro = filtros.And(
            filtros.Eq("_id", eventoIdTexto),
            filtros.Eq("AnaliseId", analiseId.ToString("D")),
            filtros.Eq("Estado", "EnvioIniciado"),
            filtros.Lte("ReservaExpiraEmUtc", agora),
            filtros.Exists("Conciliacao.Situacao", false)
        );

        var atualizacao = Builders<BsonDocument>.Update
            .Set("Conciliacao.Situacao", "Pendente")
            .Set("Conciliacao.DetectadaEmUtc", agora)
            .Set(
                "Conciliacao.Motivo",
                "Envio iniciado sem confirmacao")
            .Set("Conciliacao.Origem", "ConsumerSqs");

        var resultado = await _colecao.UpdateOneAsync(
            filtro,
            atualizacao,
            cancellationToken: cancellationToken);

        if (resultado.ModifiedCount == 1)
        {
            return true;
        }

        // Verifica se outro processo ja registrou a pendencia.
        var existente = await _colecao
            .Find(filtros.Eq("_id", eventoIdTexto))
            .FirstOrDefaultAsync(cancellationToken);

        if (existente is not null &&
            existente.GetValue("AnaliseId", "").AsString ==
                analiseId.ToString("D") &&
            existente.GetValue("Estado", "").AsString ==
                "EnvioIniciado" &&
            existente.Contains("Conciliacao") &&
            existente["Conciliacao"].IsBsonDocument &&
            existente["Conciliacao"].AsBsonDocument
                .GetValue("Situacao", "").AsString is "Pendente" or "Encerrada")
        {
            return false;
        }

        throw new InvalidOperationException(
            "Nao foi possivel registrar a pendencia de conciliacao. " +
            "O estado do evento deve ser investigado.");
    }
}
