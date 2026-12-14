using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;

namespace AnaliseDocumental.Notificacoes.Consumer;

public sealed class Worker : BackgroundService
{
    private readonly IAmazonSQS _sqs;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<Worker> _logger;
    private readonly string _queueUrl;

    public Worker(
        IAmazonSQS sqs,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<Worker> logger)
    {
        _sqs = sqs;
        _scopeFactory = scopeFactory;
        _logger = logger;

        _queueUrl = configuration["Sqs:QueueUrl"]
            ?? throw new InvalidOperationException(
                "Fila SQS nao configurada.");
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Consumer de Notificacoes iniciado.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var resposta = await _sqs.ReceiveMessageAsync(
                    new ReceiveMessageRequest
                    {
                        QueueUrl = _queueUrl,
                        MaxNumberOfMessages = 1,
                        WaitTimeSeconds = 5,
                        VisibilityTimeout = 30
                    },
                    stoppingToken);

                foreach (var mensagem in resposta.Messages ?? [])
                {
                    using var escopoMensagem = _logger.BeginScope(
                        "SqsMessageId={SqsMessageId}",
                        mensagem.MessageId ?? "desconhecido");
                    using var escopoEvento = CriarEscopoEvento(mensagem.Body);
                    try
                    {
                        await ProcessarMensagemAsync(
                            mensagem,
                            stoppingToken);
                    }
                    catch (OperationCanceledException)
                        when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (NotificacaoRequerConciliacaoException ex)
                    {
                        // O resultado do envio anterior e incerto.
                        // Nunca reenviar ou confirmar automaticamente.

                        try
                        {
                            using var scope = _scopeFactory.CreateScope();

                            var registro = scope.ServiceProvider
                                .GetRequiredService<IRegistroPendenciaConciliacaoStore>();

                            var criada = await registro.RegistrarAsync(
                                ex.EventoId,
                                ex.AnaliseId,
                                stoppingToken);

                            _logger.LogWarning(
                                "CONCILIACAO NECESSARIA: EventoId={EventoId}, AnaliseId={AnaliseId}, MessageId={MessageId}, NovaPendencia={NovaPendencia}. Mensagem nao confirmada.",
                                ex.EventoId,
                                ex.AnaliseId,
                                mensagem.MessageId,
                                criada);
                        }
                        catch (OperationCanceledException)
                            when (stoppingToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception erroRegistro)
                        {
                            _logger.LogError(
                                erroRegistro,
                                "Falha ao registrar conciliacao do EventoId={EventoId}. Mensagem SQS {MessageId} nao confirmada.",
                                ex.EventoId,
                                mensagem.MessageId);
                        }
                    }
                    catch (Exception ex)
                    {
                        // Nao confirma a mensagem em caso de falha.
                        // O SQS podera entrega-la novamente.
                        _logger.LogError(
                            ex,
                            "Falha ao processar mensagem SQS {MessageId}.",
                            mensagem.MessageId);
                    }
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Falha na comunicacao com o SQS.");

                try
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(3),
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        _logger.LogInformation(
            "Consumer de Notificacoes finalizado.");
    }

    private async Task ProcessarMensagemAsync(
        Message mensagem,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var processor = scope.ServiceProvider
            .GetRequiredService<NotificacaoConsumerProcessor>();

        var resultado = await processor.ProcessarAsync(
            mensagem.Body,
            cancellationToken);

        if (resultado ==
            ResultadoProcessamentoNotificacao.EncerradaIndeterminada)
        {
            // Encerramento administrativo persistido.
            // Nao representa comprovacao de entrega de email.
            _logger.LogWarning(
                "Mensagem SQS {MessageId}: conciliacao encerrada como indeterminada. Envio nao comprovado. Reconhecimento operacional da mensagem.",
                mensagem.MessageId);
        }
        else if (resultado ==
            ResultadoProcessamentoNotificacao.JaProcessado)
        {
            _logger.LogInformation(
                "Mensagem SQS {MessageId}: evento ja processado.",
                mensagem.MessageId);
        }
        else if (resultado ==
            ResultadoProcessamentoNotificacao.Processado)
        {
            _logger.LogInformation(
                "Mensagem SQS {MessageId}: processamento da notificacao concluido.",
                mensagem.MessageId);
        }
        else
        {
            throw new InvalidOperationException(
                $"Resultado de processamento desconhecido: {resultado}.");
        }

        // Confirmar somente apos o processamento bem-sucedido.
        await _sqs.DeleteMessageAsync(
            new DeleteMessageRequest
            {
                QueueUrl = _queueUrl,
                ReceiptHandle = mensagem.ReceiptHandle
            },
            cancellationToken);

        _logger.LogInformation(
            "Mensagem SQS {MessageId} confirmada.",
            mensagem.MessageId);
    }

    private IDisposable? CriarEscopoEvento(string? corpo)
    {
        try
        {
            var evento = NotificacaoAnaliseConcluidaParser.Parse(corpo);

            return _logger.BeginScope(
                "EventoId={EventoId} AnaliseId={AnaliseId}",
                evento.EventoId,
                evento.AnaliseId);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
