using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;
using MongoDB.Driver;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;

public sealed class OutboxNotificacaoRepository
    : IOutboxNotificacaoRepository
{
    private readonly IMongoCollection<OutboxNotificacaoDocument> _collection;

    public OutboxNotificacaoRepository(IMongoDatabase database)
    {
        _collection = database.GetCollection<OutboxNotificacaoDocument>(
            "outbox_notificacoes");
    }

    public async Task<OutboxNotificacaoReservada?> ReservarProximaAsync(
        CancellationToken cancellationToken = default)
    {
        var agora = DateTime.UtcNow;
        var token = Guid.NewGuid().ToString("N");

        var filtros = Builders<OutboxNotificacaoDocument>.Filter;

        var filtro =
            filtros.Eq(x => x.DataPublicacaoUtc, null) &
            (
                filtros.Eq(x => x.ReservadoAteUtc, null) |
                filtros.Lte(x => x.ReservadoAteUtc, agora)
            ) &
            (
                filtros.Eq(x => x.ProximaTentativaUtc, null) |
                filtros.Lte(x => x.ProximaTentativaUtc, agora)
            );

        var atualizacao = Builders<OutboxNotificacaoDocument>
            .Update
            .Set(x => x.TokenReserva, token)
            .Set(x => x.ReservadoAteUtc, agora.AddMinutes(5))
            .Inc(x => x.Tentativas, 1);

        var opcoes = new FindOneAndUpdateOptions<
            OutboxNotificacaoDocument,
            OutboxNotificacaoDocument>
        {
            ReturnDocument = ReturnDocument.After,
            Sort = Builders<OutboxNotificacaoDocument>
                .Sort.Ascending(x => x.DataCriacaoUtc)
        };

        var documento = await _collection.FindOneAndUpdateAsync(
            filtro,
            atualizacao,
            opcoes,
            cancellationToken);

        if (documento is null)
        {
            return null;
        }

        return new OutboxNotificacaoReservada(
            documento.Id,
            token,
            documento.TipoEvento,
            documento.MensagemJson,
            documento.EventoId,
            documento.AnaliseId,
            documento.Tentativas);
    }

    public async Task ConfirmarPublicacaoAsync(
        string id,
        string tokenReserva,
        CancellationToken cancellationToken = default)
    {
        var filtro = FiltroPorReserva(id, tokenReserva);

        var atualizacao = Builders<OutboxNotificacaoDocument>
            .Update
            .Set(x => x.DataPublicacaoUtc, DateTime.UtcNow)
            .Set(x => x.ReservadoAteUtc, null)
            .Set(x => x.TokenReserva, null)
            .Set(x => x.ProximaTentativaUtc, null)
            .Set(x => x.UltimoErro, null);

        var resultado = await _collection.UpdateOneAsync(
            filtro,
            atualizacao,
            cancellationToken: cancellationToken);

        if (resultado.MatchedCount != 1)
        {
            throw new InvalidOperationException(
                "A reserva da Outbox nao esta mais valida.");
        }
    }

    public async Task RegistrarFalhaAsync(
        string id,
        string tokenReserva,
        int tentativas,
        string tipoErro,
        CancellationToken cancellationToken = default)
    {
        var expoente = Math.Clamp(tentativas, 1, 8);

        var atrasoSegundos = Math.Min(
            900,
            (int)Math.Pow(2, expoente) * 5);

        var erro = string.IsNullOrWhiteSpace(tipoErro)
            ? "ErroNaoIdentificado"
            : tipoErro[..Math.Min(tipoErro.Length, 120)];

        var filtro = FiltroPorReserva(id, tokenReserva);

        var atualizacao = Builders<OutboxNotificacaoDocument>
            .Update
            .Set(x => x.UltimoErro, erro)
            .Set(
                x => x.ProximaTentativaUtc,
                DateTime.UtcNow.AddSeconds(atrasoSegundos))
            .Set(x => x.ReservadoAteUtc, null)
            .Set(x => x.TokenReserva, null);

        var resultado = await _collection.UpdateOneAsync(
            filtro,
            atualizacao,
            cancellationToken: cancellationToken);

        if (resultado.MatchedCount != 1)
        {
            throw new InvalidOperationException(
                "Nao foi possivel registrar a falha: reserva invalida.");
        }
    }

    private static FilterDefinition<OutboxNotificacaoDocument>
        FiltroPorReserva(string id, string tokenReserva)
    {
        var filtros = Builders<OutboxNotificacaoDocument>.Filter;

        return
            filtros.Eq(x => x.Id, id) &
            filtros.Eq(x => x.TokenReserva, tokenReserva) &
            filtros.Eq(x => x.DataPublicacaoUtc, null);
    }
}
