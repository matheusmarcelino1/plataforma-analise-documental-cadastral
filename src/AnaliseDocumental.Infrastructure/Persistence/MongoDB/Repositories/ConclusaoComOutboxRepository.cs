using System.Text.Json;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Notificacoes.Events;
using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;
using MongoDB.Driver;

using AnaliseDocumentalEntity =
    global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;

public sealed class ConclusaoComOutboxRepository
    : IConclusaoComOutboxRepository
{
    private readonly IMongoClient _mongoClient;

    private readonly IMongoCollection<AnaliseDocumentalDocument> _analises;

    private readonly IMongoCollection<OutboxNotificacaoDocument> _outbox;

    public ConclusaoComOutboxRepository(
        IMongoClient mongoClient,
        IMongoDatabase database)
    {
        _mongoClient = mongoClient;

        _analises = database.GetCollection<AnaliseDocumentalDocument>(
            "analises_documentais");

        _outbox = database.GetCollection<OutboxNotificacaoDocument>(
            "outbox_notificacoes");
    }

    public async Task SalvarConclusaoAsync(
        AnaliseDocumentalEntity analise,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(analise);

        if (analise.Status != StatusProcessamento.Concluido ||
            analise.ResultadoAnalise is null ||
            analise.DataAnaliseIa is null)
        {
            throw new InvalidOperationException(
                "A análise precisa estar concluída para gerar a Outbox.");
        }

        var resultado = analise.ResultadoAnalise;

        var resultadoDocument = new ResultadoAnaliseDocument
        {
            TipoDocumento = resultado.TipoDocumento,
            NomeCompativel = resultado.NomeCompativel,
            CpfCompativel = resultado.CpfCompativel,
            QualidadeDocumento = (int)resultado.QualidadeDocumento,
            DocumentoLegivel = resultado.DocumentoLegivel,
            InformacoesAusentes = resultado.InformacoesAusentes.ToList(),
            Inconsistencias = resultado.Inconsistencias.ToList(),
            Resumo = resultado.Resumo,
            Observacoes = resultado.Observacoes
        };

        var notificacao = new NotificacaoAnaliseConcluida(
            Guid.NewGuid(),
            analise.Id,
            analise.DataAnaliseIa.Value);

        var documentoOutbox = new OutboxNotificacaoDocument
        {
            Id = $"analise-concluida:{analise.Id:D}",
            EventoId = notificacao.EventoId,
            AnaliseId = notificacao.AnaliseId,
            TipoEvento = nameof(NotificacaoAnaliseConcluida),
            MensagemJson = JsonSerializer.Serialize(
                notificacao,
                new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                }),
            DataCriacaoUtc = DateTime.UtcNow,
            DataPublicacaoUtc = null,
            Tentativas = 0,
            UltimoErro = null
        };

        using var session = await _mongoClient.StartSessionAsync(
            cancellationToken: cancellationToken);

        var opcoesTransacao = new TransactionOptions(
            readConcern: ReadConcern.Snapshot,
            writeConcern: WriteConcern.WMajority,
            readPreference: ReadPreference.Primary);

        await session.WithTransactionAsync(
            async (sessao, ct) =>
            {
                var filtro = Builders<AnaliseDocumentalDocument>
                    .Filter.Eq(x => x.Id, analise.Id)
                    & Builders<AnaliseDocumentalDocument>
                        .Filter.Eq(
                            x => x.Status,
                            (int)StatusProcessamento.Processando);

                var atualizacao = Builders<AnaliseDocumentalDocument>
                    .Update
                    .Set(x => x.Status, (int)StatusProcessamento.Concluido)
                    .Set(x => x.ResultadoAnalise, resultadoDocument)
                    .Set(x => x.DataAnaliseIa, analise.DataAnaliseIa)
                    .Set(x => x.DataAtualizacao, analise.DataAtualizacao);

                var resultadoAtualizacao = await _analises.UpdateOneAsync(
                    sessao,
                    filtro,
                    atualizacao,
                    cancellationToken: ct);

                if (resultadoAtualizacao.MatchedCount != 1)
                {
                    throw new InvalidOperationException(
                        "A análise não está em Processando ou já foi concluída.");
                }

                await _outbox.InsertOneAsync(
                    sessao,
                    documentoOutbox,
                    cancellationToken: ct);

                return true;
            },
            opcoesTransacao,
            cancellationToken);
    }
}
