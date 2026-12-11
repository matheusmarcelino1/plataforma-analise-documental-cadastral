using System.Text.Json;
using AnaliseDocumental.Application.Abstractions.Messaging;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.AnalisesDocumentais.Events;
using AnaliseDocumental.Domain.Enums;
using Confluent.Kafka;

namespace AnaliseDocumental.Worker;

/// <summary>
/// Reprocessa sob demanda apenas uma análise que tenha uma mensagem
/// registrada na DLQ e esteja marcada como ErroProcessamento.
/// Não é um consumidor automático: é iniciado via argumento de linha de comando.
/// </summary>
public sealed class DlqReprocessador : BackgroundService
{
    private readonly ILogger<DlqReprocessador> _logger;
    private readonly IConfiguration _configuration;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventoPublisher _eventoPublisher;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly Guid _analiseId;

    public DlqReprocessador(
        ILogger<DlqReprocessador> logger,
        IConfiguration configuration,
        IServiceScopeFactory scopeFactory,
        IEventoPublisher eventoPublisher,
        IHostApplicationLifetime lifetime,
        Guid analiseId)
    {
        _logger = logger;
        _configuration = configuration;
        _scopeFactory = scopeFactory;
        _eventoPublisher = eventoPublisher;
        _lifetime = lifetime;
        _analiseId = analiseId;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await ReprocessarAsync(stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Reprocessamento cancelado para {AnaliseId}.", _analiseId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Falha ao solicitar reprocessamento da análise {AnaliseId}.",
                _analiseId);
            Environment.ExitCode = 1;
        }
        finally
        {
            _lifetime.StopApplication();
        }
    }

    private async Task ReprocessarAsync(CancellationToken cancellationToken)
    {
        var bootstrap = _configuration["Kafka:BootstrapServers"]
            ?? throw new InvalidOperationException(
                "Kafka:BootstrapServers não configurado.");

        var topicoOrigem = _configuration["Kafka:DocumentoRecebidoTopic"]
            ?? throw new InvalidOperationException(
                "Kafka:DocumentoRecebidoTopic não configurado.");

        var topicoDlq = _configuration["Kafka:DocumentoRecebidoDlqTopic"]
            ?? throw new InvalidOperationException(
                "Kafka:DocumentoRecebidoDlqTopic não configurado.");

        using var scope = _scopeFactory.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<IAnaliseDocumentalRepository>();

        var analise = await repository.BuscarPorIdAsync(
            _analiseId, cancellationToken);

        if (analise is null)
        {
            throw new InvalidOperationException(
                $"Análise {_analiseId} não encontrada no MongoDB.");
        }

        if (analise.Status == StatusProcessamento.Concluido)
        {
            _logger.LogInformation(
                "Análise {AnaliseId} já concluída. Nenhum evento republicado.",
                _analiseId);
            return;
        }

        if (analise.Status != StatusProcessamento.ErroProcessamento)
        {
            throw new InvalidOperationException(
                $"A análise {_analiseId} está em {analise.Status}. " +
                "Reprocessamento só é permitido para ErroProcessamento.");
        }

        // Um grupo único consulta a DLQ desde o começo, sem alterar
        // os offsets do Worker principal nem de outros consumidores.
        var consumerConfig = new ConsumerConfig
        {
            BootstrapServers = bootstrap,
            GroupId = $"analise-documental-dlq-manual-{Guid.NewGuid():N}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };

        using var consumer = new ConsumerBuilder<string, string>(
            consumerConfig).Build();

        consumer.Subscribe(topicoDlq);

        try
        {
            var limite = DateTime.UtcNow.AddSeconds(30);

            while (DateTime.UtcNow < limite &&
                   !cancellationToken.IsCancellationRequested)
            {
                var mensagem = consumer.Consume(TimeSpan.FromSeconds(1));

                if (mensagem is null ||
                    string.IsNullOrWhiteSpace(mensagem.Message.Value))
                {
                    continue;
                }

                DocumentoRecebidoFalhaEvent? falha;

                try
                {
                    falha = JsonSerializer
                        .Deserialize<DocumentoRecebidoFalhaEvent>(
                            mensagem.Message.Value);
                }
                catch (JsonException)
                {
                    _logger.LogWarning(
                        "Mensagem inválida na DLQ. Partition: {Partition}, Offset: {Offset}.",
                        mensagem.Partition.Value,
                        mensagem.Offset.Value);
                    continue;
                }

                if (falha is null || falha.AnaliseId != _analiseId)
                {
                    continue;
                }

                if (falha.TopicoOrigem != topicoOrigem ||
                    string.IsNullOrWhiteSpace(falha.ChaveStorage) ||
                    falha.ChaveStorage != analise.Arquivo.ChaveStorage)
                {
                    throw new InvalidOperationException(
                        "A mensagem da DLQ não corresponde ao tópico/arquivo " +
                        "persistido para esta análise. Republicação cancelada.");
                }

                // Revalida o estado imediatamente antes de publicar.
                // Isso não substitui uma trava distribuída/compare-and-set.
                var atual = await repository.BuscarPorIdAsync(
                    _analiseId, cancellationToken);

                if (atual is null ||
                    atual.Status != StatusProcessamento.ErroProcessamento)
                {
                    _logger.LogWarning(
                        "Estado da análise {AnaliseId} mudou durante a consulta. " +
                        "Nenhum evento republicado.", _analiseId);
                    return;
                }

                var dataRecebimento =
                    falha.DataRecebimento ?? atual.DataCriacao;

                // Reutiliza o contrato tipado do evento de entrada.
                var eventoOriginal = new DocumentoRecebidoEvent(
                    _analiseId,
                    falha.ChaveStorage,
                    dataRecebimento);

                await _eventoPublisher.PublicarAsync(
                    topicoOrigem,
                    _analiseId.ToString(),
                    eventoOriginal,
                    cancellationToken);

                _logger.LogInformation(
                    "Reprocessamento solicitado para {AnaliseId}. " +
                    "Origem DLQ: partition {Partition}, offset {Offset}. " +
                    "O Worker principal deverá consumir o novo evento.",
                    _analiseId,
                    mensagem.Partition.Value,
                    mensagem.Offset.Value);

                return;
            }

            throw new TimeoutException(
                $"Mensagem da análise {_analiseId} não encontrada " +
                "na DLQ no intervalo de consulta.");
        }
        finally
        {
            consumer.Close();
        }
    }
}
