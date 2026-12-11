using System.Text.Json;
using AnaliseDocumental.Application.Abstractions.Messaging;
using AnaliseDocumental.Application.Abstractions.Ocr;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Abstractions.Storage;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.AnalisarDocumentoComIa;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.IniciarProcessamento;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.RegistrarResultadoOcr;
using AnaliseDocumental.Application.AnalisesDocumentais.Events;
using AnaliseDocumental.Domain.Enums;
using Confluent.Kafka;

namespace AnaliseDocumental.Worker;

public sealed class DocumentoRecebidoWorker
    : BackgroundService
{
    private readonly ILogger<DocumentoRecebidoWorker> _logger;
    private readonly IConfiguration _configuration;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventoPublisher _eventoPublisher;

    public DocumentoRecebidoWorker(
        ILogger<DocumentoRecebidoWorker> logger,
        IConfiguration configuration,
        IServiceScopeFactory scopeFactory,
        IEventoPublisher eventoPublisher)
    {
        _logger = logger;
        _configuration = configuration;
        _scopeFactory = scopeFactory;
        _eventoPublisher = eventoPublisher;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var bootstrapServers =
            _configuration[
                "Kafka:BootstrapServers"]
            ?? throw new InvalidOperationException(
                "Kafka:BootstrapServers não configurado.");

        var topico =
            _configuration[
                "Kafka:DocumentoRecebidoTopic"]
            ?? throw new InvalidOperationException(
                "Kafka:DocumentoRecebidoTopic não configurado.");

        var groupId =
            _configuration[
                "Kafka:GroupId"]
            ?? throw new InvalidOperationException(
                "Kafka:GroupId não configurado.");

        var consumerConfig =
            new ConsumerConfig
            {
                BootstrapServers =
                    bootstrapServers,

                GroupId =
                    groupId,

                AutoOffsetReset =
                    AutoOffsetReset.Earliest,

                EnableAutoCommit =
                    false
            };

        using var consumer =
            new ConsumerBuilder<string, string>(
                consumerConfig)
            .Build();

        consumer.Subscribe(
            topico);

        _logger.LogInformation(
            "Worker iniciado. Tópico: {Topico}. GroupId: {GroupId}",
            topico,
            groupId);

        try
        {
            while (!stoppingToken
                .IsCancellationRequested)
            {
                ConsumeResult<string, string> mensagem;

                try
                {
                    mensagem =
                        consumer.Consume(
                            stoppingToken);
                }
                catch (ConsumeException ex)
                {
                    _logger.LogError(
                        ex,
                        "Erro ao consumir mensagem do Kafka.");

                    continue;
                }

                DocumentoRecebidoEvent? evento;

                try
                {
                    evento =
                        JsonSerializer
                            .Deserialize<DocumentoRecebidoEvent>(
                                mensagem.Message.Value);

                    if (evento is null)
                    {
                        throw new JsonException(
                            "Evento desserializado como null.");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Mensagem Kafka inválida. Partition: {Partition}. Offset: {Offset}",
                        mensagem.Partition.Value,
                        mensagem.Offset.Value);

                    await PublicarNaDlqAsync(
                        mensagem,
                        null,
                        ex,
                        0,
                        stoppingToken);

                    consumer.Commit(
                        mensagem);

                    continue;
                }

                // O método só retorna se a análise for processada
                // ou se a mensagem tiver sido publicada na DLQ.
                var processadoComSucesso =
                    await ProcessarComRetryAsync(
                        mensagem,
                        evento,
                        stoppingToken);

                consumer.Commit(mensagem);

                if (processadoComSucesso)
                {
                    _logger.LogInformation(
                        "Mensagem processada e offset confirmado. AnaliseId: {AnaliseId}. Partition: {Partition}. Offset: {Offset}",
                        evento.AnaliseId,
                        mensagem.Partition.Value,
                        mensagem.Offset.Value);
                }
                else
                {
                    _logger.LogWarning(
                        "Mensagem original confirmada após encaminhamento à DLQ. AnaliseId: {AnaliseId}. Partition: {Partition}. Offset: {Offset}",
                        evento.AnaliseId,
                        mensagem.Partition.Value,
                        mensagem.Offset.Value);
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken
                .IsCancellationRequested)
        {
            _logger.LogInformation(
                "Worker sendo encerrado.");
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task<bool> ProcessarComRetryAsync(
        ConsumeResult<string, string> mensagem,
        DocumentoRecebidoEvent evento,
        CancellationToken cancellationToken)
    {
        var maxTentativas = 3;

        if (int.TryParse(
                _configuration[
                    "Kafka:MaxTentativas"],
                out var maxTentativasConfigurado)
            && maxTentativasConfigurado > 0)
        {
            maxTentativas =
                maxTentativasConfigurado;
        }

        var intervaloRetrySegundos = 2;

        if (int.TryParse(
                _configuration[
                    "Kafka:IntervaloRetrySegundos"],
                out var intervaloConfigurado)
            && intervaloConfigurado > 0)
        {
            intervaloRetrySegundos =
                intervaloConfigurado;
        }

        Exception? ultimoErro = null;

        for (
            var tentativa = 1;
            tentativa <= maxTentativas;
            tentativa++)
        {
            try
            {
                _logger.LogInformation(
                    "Processando análise {AnaliseId}. Tentativa {Tentativa}/{MaxTentativas}.",
                    evento.AnaliseId,
                    tentativa,
                    maxTentativas);

                await ProcessarMensagemAsync(
                    evento,
                    cancellationToken);

                return true;
            }
            catch (OperationCanceledException)
                when (cancellationToken
                    .IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                ultimoErro = ex;

                _logger.LogWarning(
                    ex,
                    "Falha ao processar análise {AnaliseId}. Tentativa {Tentativa}/{MaxTentativas}.",
                    evento.AnaliseId,
                    tentativa,
                    maxTentativas);

                if (tentativa < maxTentativas)
                {
                    var espera =
                        TimeSpan.FromSeconds(
                            intervaloRetrySegundos
                            * tentativa);

                    await Task.Delay(
                        espera,
                        cancellationToken);
                }
            }
        }

        // Ao esgotar as tentativas, registra a falha no MongoDB.
        // Se a atualização falhar, não publicamos na DLQ e não
        // confirmamos o offset; o Kafka poderá reentregar a mensagem.
        await RegistrarFalhaSeNecessarioAsync(
            evento.AnaliseId,
            cancellationToken);

        await PublicarNaDlqAsync(
            mensagem,
            evento,
            ultimoErro
                ?? new InvalidOperationException(
                    "Erro desconhecido durante processamento."),
            maxTentativas,
            cancellationToken);

        // false = encaminhada à DLQ (e não concluída com sucesso).
        return false;
    }

    private async Task RegistrarFalhaSeNecessarioAsync(
        Guid analiseId,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<IAnaliseDocumentalRepository>();

        var analise = await repository.BuscarPorIdAsync(
            analiseId, cancellationToken);

        if (analise is null)
        {
            _logger.LogWarning(
                "Não foi possível registrar falha: análise {AnaliseId} inexistente.",
                analiseId);

            return;
        }

        if (analise.Status != StatusProcessamento.Processando)
        {
            _logger.LogInformation(
                "Registro de falha ignorado para análise {AnaliseId} no status {Status}.",
                analiseId, analise.Status);

            return;
        }

        analise.RegistrarFalhaProcessamento();

        await repository.AtualizarAsync(
            analise, cancellationToken);

        _logger.LogWarning(
            "Análise {AnaliseId} marcada como ErroProcessamento.",
            analiseId);
    }

    private async Task ProcessarMensagemAsync(
        DocumentoRecebidoEvent evento,
        CancellationToken cancellationToken)
    {
        using var scope =
            _scopeFactory.CreateScope();

        var repository =
            scope.ServiceProvider
                .GetRequiredService<
                    IAnaliseDocumentalRepository>();

        var arquivoStorage =
            scope.ServiceProvider
                .GetRequiredService<
                    IArquivoStorage>();

        var ocrService =
            scope.ServiceProvider
                .GetRequiredService<
                    IOcrService>();

        var iniciarProcessamentoHandler =
            scope.ServiceProvider
                .GetRequiredService<
                    IniciarProcessamentoHandler>();

        var registrarResultadoOcrHandler =
            scope.ServiceProvider
                .GetRequiredService<
                    RegistrarResultadoOcrHandler>();

        var analisarDocumentoComIaHandler =
            scope.ServiceProvider
                .GetRequiredService<
                    AnalisarDocumentoComIaHandler>();


        // ==================================================
        // Estado atual
        // ==================================================

        var analise =
            await repository.BuscarPorIdAsync(
                evento.AnaliseId,
                cancellationToken);

        if (analise is null)
        {
            throw new InvalidOperationException(
                $"Análise {evento.AnaliseId} não encontrada.");
        }


        // ==================================================
        // Idempotência completa
        // ==================================================

        if (analise.Status ==
            StatusProcessamento.Concluido)
        {
            _logger.LogInformation(
                "Análise {AnaliseId} já está concluída. Processamento ignorado.",
                evento.AnaliseId);

            return;
        }


        // ==================================================
        // Iniciar processamento
        // ==================================================

        if (analise.Status ==
                StatusProcessamento.PendenteProcessamento ||
            analise.Status ==
                StatusProcessamento.ErroProcessamento)
        {
            await iniciarProcessamentoHandler
                .HandleAsync(
                    new IniciarProcessamentoCommand(
                        evento.AnaliseId),
                    cancellationToken);
        }


        // ==================================================
        // OCR
        // ==================================================

        if (string.IsNullOrWhiteSpace(
            analise.TextoExtraido))
        {
            await using var arquivo =
                await arquivoStorage.BuscarAsync(
                    evento.ChaveStorage,
                    cancellationToken);

            var nomeArquivo =
                Path.GetFileName(
                    evento.ChaveStorage);

            var resultadoOcr =
                await ocrService.ExtrairTextoAsync(
                    arquivo,
                    nomeArquivo,
                    cancellationToken);

            await registrarResultadoOcrHandler
                .HandleAsync(
                    new RegistrarResultadoOcrCommand(
                        evento.AnaliseId,
                        resultadoOcr.Texto,
                        resultadoOcr.ConfiancaMedia),
                    cancellationToken);

            _logger.LogInformation(
                "OCR concluído. AnaliseId: {AnaliseId}. Caracteres: {QuantidadeCaracteres}. Confiança média: {Confianca:F2}%.",
                evento.AnaliseId,
                resultadoOcr.Texto.Length,
                resultadoOcr.ConfiancaMedia);
        }
        else
        {
            _logger.LogInformation(
                "OCR já existente para a análise {AnaliseId}. Nova execução ignorada.",
                evento.AnaliseId);
        }


        // ==================================================
        // IA
        // ==================================================

        _logger.LogInformation(
            "Iniciando análise por IA. AnaliseId: {AnaliseId}.",
            evento.AnaliseId);

        await analisarDocumentoComIaHandler
            .HandleAsync(
                new AnalisarDocumentoComIaCommand(
                    evento.AnaliseId),
                cancellationToken);

        _logger.LogInformation(
            "Análise por IA concluída. AnaliseId: {AnaliseId}.",
            evento.AnaliseId);
    }

    private async Task PublicarNaDlqAsync(
        ConsumeResult<string, string> mensagem,
        DocumentoRecebidoEvent? evento,
        Exception exception,
        int tentativas,
        CancellationToken cancellationToken)
    {
        var topicoDlq =
            _configuration[
                "Kafka:DocumentoRecebidoDlqTopic"]
            ?? throw new InvalidOperationException(
                "Kafka:DocumentoRecebidoDlqTopic não configurado.");

        var eventoFalha =
            new DocumentoRecebidoFalhaEvent(
                evento?.AnaliseId,
                evento?.ChaveStorage,
                evento?.DataRecebimento,
                mensagem.Message.Key,
                mensagem.Topic,
                mensagem.Partition.Value,
                mensagem.Offset.Value,
                tentativas,
                exception.GetType().Name,
                exception.Message,
                DateTime.UtcNow);

        var chave =
            evento?.AnaliseId.ToString()
            ?? mensagem.Message.Key
            ?? Guid.NewGuid().ToString();

        await _eventoPublisher
            .PublicarAsync(
                topicoDlq,
                chave,
                eventoFalha,
                cancellationToken);

        _logger.LogWarning(
            "Mensagem enviada para DLQ. Tópico origem: {Topico}. Partition: {Partition}. Offset: {Offset}.",
            mensagem.Topic,
            mensagem.Partition.Value,
            mensagem.Offset.Value);
    }
}