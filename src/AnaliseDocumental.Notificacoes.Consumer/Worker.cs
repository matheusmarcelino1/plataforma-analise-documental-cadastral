using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Microsoft.Extensions.Hosting;

namespace AnaliseDocumental.Notificacoes.Consumer;

public sealed class Worker : BackgroundService
{
    private readonly IAmazonSQS _sqs;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<Worker> _logger;
    private readonly string _queueUrl;
    private readonly bool _renovarVisibilidadeE2e;

    public Worker(
        IAmazonSQS sqs,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<Worker> logger,
        IHostEnvironment? ambiente = null)
    {
        _sqs = sqs;
        _scopeFactory = scopeFactory;
        _logger = logger;

        _queueUrl = configuration["Sqs:QueueUrl"]
            ?? throw new InvalidOperationException(
                "Fila SQS nao configurada.");

        // Opt-in seguro: somente true explicito habilita a renovacao.
        // Ausente, false ou invalido mantem a renovacao DESATIVADA.
        // A guarda de ambiente E2E abaixo continua obrigatoria para true.
        var configuracaoRenovacao = configuration[
            "Notificacoes:Consumer:RenovarVisibilidadeE2e"];
        _renovarVisibilidadeE2e =
            bool.TryParse(configuracaoRenovacao, out var renovacaoHabilitada) &&
            renovacaoHabilitada;

        if (_renovarVisibilidadeE2e &&
            (ambiente is null ||
             !EmailNotificacaoSimuladoAtrasoE2eSender.Permite(
                 configuration, ambiente)))
        {
            throw new InvalidOperationException(
                "Renovacao de visibilidade permitida somente no E2E local com email simulado atrasado.");
        }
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

        ResultadoProcessamentoNotificacao resultado;
        if (_renovarVisibilidadeE2e)
        {
            // O prazo SQS e renovado enquanto o processor ainda trabalha.
            // Falha de renovacao cancela o processor e impede DeleteMessage.
            using var processamentoCts =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var tarefaRenovacao = RenovarVisibilidadeAteFimAsync(
                mensagem, processamentoCts);
            try
            {
                resultado = await processor.ProcessarAsync(
                    mensagem.Body, processamentoCts.Token);
            }
            finally
            {
                processamentoCts.Cancel();
                // Observa falhas do monitor antes de confirmar o SQS.
                await tarefaRenovacao;
            }
        }
        else
        {
            resultado = await processor.ProcessarAsync(
                mensagem.Body, cancellationToken);
        }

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

    private async Task RenovarVisibilidadeAteFimAsync(
        Message mensagem,
        CancellationTokenSource processamentoCts)
    {
        const int intervaloSegundos = 15;
        const int visibilidadeSegundos = 30;
        const int maximoRenovacoes = 16; // Limite de ~4 min, abaixo da reserva Mongo de 5 min.

        var token = processamentoCts.Token;
        try
        {
            for (var i = 0; i < maximoRenovacoes; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(intervaloSegundos), token);
                await _sqs.ChangeMessageVisibilityAsync(
                    new ChangeMessageVisibilityRequest
                    {
                        QueueUrl = _queueUrl,
                        ReceiptHandle = mensagem.ReceiptHandle,
                        VisibilityTimeout = visibilidadeSegundos
                    },
                    token);

                _logger.LogInformation(
                    "Visibilidade SQS renovada para a mensagem {MessageId}. Renovacao {Numero}/{Maximo}.",
                    mensagem.MessageId, i + 1, maximoRenovacoes);
            }

            throw new TimeoutException(
                "Limite E2E de renovacoes SQS atingido. Processamento requer avaliacao.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Finalizacao normal ou cancelamento vinculado do processamento.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Falha na renovacao de visibilidade SQS para {MessageId}. Nao confirmar automaticamente.",
                mensagem.MessageId);
            // Um envio iniciado pode exigir conciliacao, nunca reenvio automatico.
            processamentoCts.Cancel();
            throw;
        }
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
