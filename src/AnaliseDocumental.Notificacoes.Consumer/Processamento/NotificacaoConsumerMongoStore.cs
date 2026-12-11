using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Domain.Enums;
using MongoDB.Bson;
using MongoDB.Driver;

namespace AnaliseDocumental.Notificacoes.Consumer.Processamento;

public sealed class NotificacaoConsumerMongoStore : INotificacaoConsumerStore
{
    private readonly IAnaliseDocumentalRepository _repository;
    private readonly IMongoCollection<BsonDocument> _processadas;

    public NotificacaoConsumerMongoStore(
        IAnaliseDocumentalRepository repository,
        IMongoDatabase database)
    {
        _repository = repository;
        _processadas = database.GetCollection<BsonDocument>(
            "notificacoes_processadas_teste");
    }

    public async Task<bool> JaProcessadoAsync(
        Guid eventoId,
        CancellationToken cancellationToken)
    {
        var filtro = Builders<BsonDocument>.Filter.Eq(
            "_id",
            eventoId.ToString("D"));

        var existente = await _processadas
            .Find(filtro)
            .FirstOrDefaultAsync(cancellationToken);

        return existente is not null;
    }

    public async Task<string?>
        ObterDestinatarioDaAnaliseConcluidaAsync(
            Guid analiseId,
            CancellationToken cancellationToken)
    {
        var analise = await _repository.BuscarPorIdAsync(
            analiseId,
            cancellationToken);

        if (analise is null ||
            analise.Status != StatusProcessamento.Concluido)
        {
            return null;
        }

        return analise.Email.Valor;
    }

    public async Task RegistrarProcessamentoAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken)
    {
        var registro = new BsonDocument
        {
            { "_id", eventoId.ToString("D") },
            { "AnaliseId", analiseId.ToString("D") },
            { "ProcessadoEmUtc", DateTime.UtcNow },
            { "TipoProcessamento", "EmailSimulado" }
        };

        await _processadas.InsertOneAsync(
            registro,
            cancellationToken: cancellationToken);
    }
}
