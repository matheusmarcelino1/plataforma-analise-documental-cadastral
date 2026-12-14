using MongoDB.Bson;
using MongoDB.Driver;

namespace AnaliseDocumental.Notificacoes.Consumer.Processamento;

public sealed class ControleEnvioNotificacaoMongoStore
    : IControleEnvioNotificacaoStore
{
    private const string Reservada = "Reservada";
    private const string EnvioIniciado = "EnvioIniciado";
    private const string Concluida = "Concluida";

    private static readonly TimeSpan DuracaoReserva =
        TimeSpan.FromMinutes(5);

    private readonly IMongoCollection<BsonDocument> _colecao;

    public ControleEnvioNotificacaoMongoStore(IMongoDatabase database)
    {
        _colecao = database.GetCollection<BsonDocument>(
            "controle_envio_notificacoes_teste");
    }

    public async Task<ResultadoReservaEnvio> TentarReservarAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken)
    {
        if (eventoId == Guid.Empty || analiseId == Guid.Empty)
            throw new ArgumentException("Identificadores invalidos.");

        var agora = DateTime.UtcNow;
        var token = Guid.NewGuid();

        var documento = new BsonDocument
        {
            { "_id", eventoId.ToString("D") },
            { "AnaliseId", analiseId.ToString("D") },
            { "Estado", Reservada },
            { "TokenReserva", token.ToString("D") },
            { "ReservaExpiraEmUtc", agora.Add(DuracaoReserva) },
            { "CriadoEmUtc", agora }
        };

        try
        {
            await _colecao.InsertOneAsync(
                documento,
                cancellationToken: cancellationToken);

            return new ResultadoReservaEnvio(
                SituacaoReservaEnvio.Reservada,
                token);
        }
        catch (MongoWriteException ex)
            when (ex.WriteError.Code == 11000)
        {
            // Outro Consumer ja criou o registro.
        }

        var filtro = Builders<BsonDocument>.Filter;

        // Uma reserva que expirou ANTES do envio pode ser retomada.
        var filtroExpirada = filtro.And(
            filtro.Eq("_id", eventoId.ToString("D")),
            filtro.Eq("AnaliseId", analiseId.ToString("D")),
            filtro.Eq("Estado", Reservada),
            filtro.Lte("ReservaExpiraEmUtc", agora));

        var atualizacao = Builders<BsonDocument>.Update
            .Set("TokenReserva", token.ToString("D"))
            .Set("ReservaExpiraEmUtc", agora.Add(DuracaoReserva));

        var retomada = await _colecao.FindOneAndUpdateAsync(
            filtroExpirada,
            atualizacao,
            new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            },
            cancellationToken);

        if (retomada is not null)
        {
            return new ResultadoReservaEnvio(
                SituacaoReservaEnvio.Reservada,
                token);
        }

        var existente = await _colecao
            .Find(filtro.Eq("_id", eventoId.ToString("D")))
            .FirstOrDefaultAsync(cancellationToken);

        if (existente is null)
        {
            throw new InvalidOperationException(
                "Registro alterado durante a reserva. Tente novamente.");
        }

        if (existente["AnaliseId"].AsString != analiseId.ToString("D"))
        {
            throw new InvalidOperationException(
                "Evento associado a outra analise.");
        }

        var estado = existente["Estado"].AsString;

        if (estado == Concluida)
        {
            return new ResultadoReservaEnvio(
                SituacaoReservaEnvio.JaConcluida,
                null);
        }

        if (estado == Reservada)
        {
            return new ResultadoReservaEnvio(
                SituacaoReservaEnvio.EmProcessamento,
                null);
        }

        if (estado == EnvioIniciado)
        {
            // Encerramento administrativo persistido.
            // Nao significa que o email foi entregue.
            if (existente.TryGetValue(
                    "Conciliacao",
                    out var valorConciliacao) &&
                valorConciliacao.IsBsonDocument)
            {
                var conciliacao =
                    valorConciliacao.AsBsonDocument;

                if (conciliacao.GetValue(
                        "Situacao", "").AsString == "Encerrada" &&
                    conciliacao.TryGetValue(
                        "Encerramento",
                        out var valorEncerramento) &&
                    valorEncerramento.IsBsonDocument &&
                    valorEncerramento.AsBsonDocument
                        .GetValue("Resultado", "").AsString ==
                            "ResultadoIndeterminado")
                {
                    return new ResultadoReservaEnvio(
                        SituacaoReservaEnvio.EncerradaIndeterminada,
                        null);
                }
            }

            var expiracao = existente["ReservaExpiraEmUtc"]
                .AsBsonDateTime.ToUniversalTime();

            var situacao = expiracao > DateTime.UtcNow
                ? SituacaoReservaEnvio.EmProcessamento
                : SituacaoReservaEnvio.RequerConciliacao;

            return new ResultadoReservaEnvio(situacao, null);
        }

        throw new InvalidOperationException(
            $"Estado de notificacao desconhecido: {estado}.");
    }

    public async Task MarcarInicioEnvioAsync(
        Guid eventoId,
        Guid tokenReserva,
        CancellationToken cancellationToken)
    {
        var agora = DateTime.UtcNow;
        var filtro = Builders<BsonDocument>.Filter;

        var condicao = filtro.And(
            filtro.Eq("_id", eventoId.ToString("D")),
            filtro.Eq("TokenReserva", tokenReserva.ToString("D")),
            filtro.Eq("Estado", Reservada),
            filtro.Gt("ReservaExpiraEmUtc", agora));

        var atualizacao = Builders<BsonDocument>.Update
            .Set("Estado", EnvioIniciado)
            .Set("InicioEnvioUtc", agora)
            .Set("ReservaExpiraEmUtc", agora.Add(DuracaoReserva));

        var resultado = await _colecao.UpdateOneAsync(
            condicao,
            atualizacao,
            cancellationToken: cancellationToken);

        if (resultado.ModifiedCount != 1)
        {
            throw new InvalidOperationException(
                "Reserva invalida, expirada ou ja utilizada.");
        }
    }

    public async Task ConfirmarEnvioAsync(
        Guid eventoId,
        Guid tokenReserva,
        string? identificadorProvedor,
        CancellationToken cancellationToken)
    {
        var filtro = Builders<BsonDocument>.Filter;

        var condicao = filtro.And(
            filtro.Eq("_id", eventoId.ToString("D")),
            filtro.Eq("TokenReserva", tokenReserva.ToString("D")),
            filtro.Eq("Estado", EnvioIniciado));

        var update = Builders<BsonDocument>.Update;

        var alteracoes = new List<UpdateDefinition<BsonDocument>>
        {
            update.Set("Estado", Concluida),
            update.Set("ConfirmadoEmUtc", DateTime.UtcNow),
            update.Unset("ReservaExpiraEmUtc")
        };

        if (!string.IsNullOrWhiteSpace(identificadorProvedor))
        {
            alteracoes.Add(
                update.Set("IdentificadorProvedor", identificadorProvedor));
        }

        var resultado = await _colecao.UpdateOneAsync(
            condicao,
            update.Combine(alteracoes),
            cancellationToken: cancellationToken);

        if (resultado.ModifiedCount != 1)
        {
            throw new InvalidOperationException(
                "Nao foi possivel confirmar o envio.");
        }
    }

    public async Task LiberarReservaAntesDoEnvioAsync(
        Guid eventoId,
        Guid tokenReserva,
        CancellationToken cancellationToken)
    {
        var filtro = Builders<BsonDocument>.Filter;

        var condicao = filtro.And(
            filtro.Eq("_id", eventoId.ToString("D")),
            filtro.Eq("TokenReserva", tokenReserva.ToString("D")),
            filtro.Eq("Estado", Reservada));

        var resultado = await _colecao.DeleteOneAsync(
            condicao,
            cancellationToken);

        if (resultado.DeletedCount != 1)
        {
            throw new InvalidOperationException(
                "A reserva nao pode ser liberada apos o inicio do envio.");
        }
    }
}
