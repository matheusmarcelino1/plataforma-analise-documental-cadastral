using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoWorkerReconhecimentoSqsTests
{
    [Theory]
    [InlineData(SituacaoReservaEnvio.Reservada, true, 1)]
    [InlineData(SituacaoReservaEnvio.JaConcluida, true, 0)]
    [InlineData(SituacaoReservaEnvio.EncerradaIndeterminada, true, 0)]
    [InlineData(SituacaoReservaEnvio.EmProcessamento, false, 0)]
    public async Task Worker_DeveReconhecerSomenteResultadosFinais(
        SituacaoReservaEnvio situacao,
        bool deveExcluir,
        int quantidadeEnvios)
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();

        var corpo = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });

        var mensagem = new Message
        {
            MessageId = Guid.NewGuid().ToString("D"),
            ReceiptHandle = "receipt-handle-ficticio",
            Body = corpo
        };

        var store = new Mock<INotificacaoConsumerStore>();

        store.Setup(x => x.JaProcessadoAsync(
                eventoId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        store.Setup(x =>
                x.ObterDestinatarioDaAnaliseConcluidaAsync(
                    analiseId,
                    It.IsAny<CancellationToken>()))
            .ReturnsAsync("teste@example.com");

        store.Setup(x => x.RegistrarProcessamentoAsync(
                eventoId,
                analiseId,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var controle = new Mock<IControleEnvioNotificacaoStore>();

        var tokenReserva = Guid.NewGuid();

        controle.Setup(x => x.TentarReservarAsync(
                eventoId,
                analiseId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoReservaEnvio(
                situacao,
                situacao == SituacaoReservaEnvio.Reservada
                    ? tokenReserva
                    : null));

        controle.Setup(x => x.MarcarInicioEnvioAsync(
                eventoId,
                tokenReserva,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        controle.Setup(x => x.ConfirmarEnvioAsync(
                eventoId,
                tokenReserva,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var sender = new Mock<IEmailNotificacaoSender>();

        sender.Setup(x => x.EnviarAsync(
                It.IsAny<SolicitacaoEnvioEmail>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);

        var processor = new NotificacaoConsumerProcessor(
            store.Object,
            sender.Object,
            controle.Object);

        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(processor)
            .BuildServiceProvider();

        var sqs = new Mock<IAmazonSQS>();

        var exclusao = new TaskCompletionSource<DeleteMessageRequest>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var segundaRecepcao = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var esperaCancelamento =
            new TaskCompletionSource<ReceiveMessageResponse>(
                TaskCreationOptions.RunContinuationsAsynchronously);

        var chamadasRecepcao = 0;

        sqs.Setup(x => x.ReceiveMessageAsync(
                It.IsAny<ReceiveMessageRequest>(),
                It.IsAny<CancellationToken>()))
            .Returns((
                ReceiveMessageRequest requisicao,
                CancellationToken cancellationToken) =>
            {
                if (Interlocked.Increment(
                        ref chamadasRecepcao) == 1)
                {
                    return Task.FromResult(
                        new ReceiveMessageResponse
                        {
                            Messages = new List<Message>
                            {
                                mensagem
                            }
                        });
                }

                segundaRecepcao.TrySetResult(true);

                cancellationToken.Register(() =>
                    esperaCancelamento.TrySetCanceled(
                        cancellationToken));

                return esperaCancelamento.Task;
            });

        sqs.Setup(x => x.DeleteMessageAsync(
                It.IsAny<DeleteMessageRequest>(),
                It.IsAny<CancellationToken>()))
            .Callback<DeleteMessageRequest, CancellationToken>(
                (requisicao, _) =>
                    exclusao.TrySetResult(requisicao))
            .ReturnsAsync(new DeleteMessageResponse());

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Sqs:QueueUrl"] = "fila-ficticia-auditoria"
                })
            .Build();

        using var worker = new Worker(
            sqs.Object,
            services.GetRequiredService<IServiceScopeFactory>(),
            configuration,
            NullLogger<Worker>.Instance);

        await worker.StartAsync(CancellationToken.None);

        try
        {
            // A segunda recepcao so comeca depois que
            // o processamento da primeira mensagem terminou.
            await segundaRecepcao.Task.WaitAsync(
                TimeSpan.FromSeconds(5));

            if (deveExcluir)
            {
                var requisicao = await exclusao.Task.WaitAsync(
                    TimeSpan.FromSeconds(5));

                Assert.Equal(
                    "fila-ficticia-auditoria",
                    requisicao.QueueUrl);

                Assert.Equal(
                    mensagem.ReceiptHandle,
                    requisicao.ReceiptHandle);

                sqs.Verify(x => x.DeleteMessageAsync(
                        It.IsAny<DeleteMessageRequest>(),
                        It.IsAny<CancellationToken>()),
                    Times.Once);
            }
            else
            {
                sqs.Verify(x => x.DeleteMessageAsync(
                        It.IsAny<DeleteMessageRequest>(),
                        It.IsAny<CancellationToken>()),
                    Times.Never);
            }

            sender.Verify(x => x.EnviarAsync(
                    It.IsAny<SolicitacaoEnvioEmail>(),
                    It.IsAny<CancellationToken>()),
                Times.Exactly(quantidadeEnvios));

            store.Verify(x => x.RegistrarProcessamentoAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()),
                Times.Exactly(quantidadeEnvios));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}