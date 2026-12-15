using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoWorkerFalhaRenovacaoE2eTests
{
    private static async Task<string?> EsperarCancelamentoDoEmailAsync(
        CancellationToken token,
        TaskCompletionSource<bool> cancelamentoObservado)
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            cancelamentoObservado.TrySetResult(true);
            throw;
        }
    }

    private static async Task<ReceiveMessageResponse> EsperarEncerramentoAsync(
        CancellationToken token)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new ReceiveMessageResponse();
    }

    [Fact]
    public async Task FalhaNaRenovacao_DeveCancelarEmailSemConfirmarSqsOuMongo()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();
        var reservaId = Guid.NewGuid();
        var corpo = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });
        var mensagem = new Message
        {
            MessageId = Guid.NewGuid().ToString("D"),
            ReceiptHandle = "receipt-handle-mock-renovacao",
            Body = corpo
        };

        var envioIniciado = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var envioCancelado = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var renovacaoTentada = new TaskCompletionSource<ChangeMessageVisibilityRequest>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var segundaRecepcao = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var store = new Mock<INotificacaoConsumerStore>();
        store.Setup(x => x.JaProcessadoAsync(eventoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        store.Setup(x => x.ObterDestinatarioDaAnaliseConcluidaAsync(
                analiseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("teste@example.com");
        store.Setup(x => x.RegistrarProcessamentoAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var controle = new Mock<IControleEnvioNotificacaoStore>();
        controle.Setup(x => x.TentarReservarAsync(
                eventoId, analiseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoReservaEnvio(
                SituacaoReservaEnvio.Reservada, reservaId));
        controle.Setup(x => x.MarcarInicioEnvioAsync(
                eventoId, reservaId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        controle.Setup(x => x.ConfirmarEnvioAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var email = new Mock<IEmailNotificacaoSender>();
        email.Setup(x => x.EnviarAsync(
                It.IsAny<SolicitacaoEnvioEmail>(), It.IsAny<CancellationToken>()))
            .Returns((SolicitacaoEnvioEmail _, CancellationToken token) =>
            {
                envioIniciado.TrySetResult(true);
                return EsperarCancelamentoDoEmailAsync(token, envioCancelado);
            });

        var sqs = new Mock<IAmazonSQS>();
        var numeroRecepcoes = 0;
        sqs.Setup(x => x.ReceiveMessageAsync(
                It.IsAny<ReceiveMessageRequest>(), It.IsAny<CancellationToken>()))
            .Returns((ReceiveMessageRequest _, CancellationToken token) =>
            {
                if (Interlocked.Increment(ref numeroRecepcoes) == 1)
                {
                    return Task.FromResult(new ReceiveMessageResponse
                    {
                        Messages = new List<Message> { mensagem }
                    });
                }
                segundaRecepcao.TrySetResult(true);
                return EsperarEncerramentoAsync(token);
            });

        sqs.Setup(x => x.ChangeMessageVisibilityAsync(
                It.IsAny<ChangeMessageVisibilityRequest>(),
                It.IsAny<CancellationToken>()))
            .Callback<ChangeMessageVisibilityRequest, CancellationToken>(
                (requisicao, _) => { renovacaoTentada.TrySetResult(requisicao); })
            .ThrowsAsync(new InvalidOperationException(
                "Falha artificial E2E ao renovar a visibilidade SQS."));

        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Sqs:QueueUrl"] =
                    "http://localhost:9324/000000000000/ad-e2e-notificacoes-123456789abc-abcdef01",
                ["Sqs:ServiceUrl"] = "http://127.0.0.1:9324",
                ["MongoDb:ConnectionString"] =
                    "mongodb://127.0.0.1:27017/?replicaSet=rs0",
                ["MongoDb:DatabaseName"] = "analise_documental_e2e_123456789abc",
                ["Notificacoes:Consumer:PermitirIntegracaoE2e"] = "true",
                ["Notificacoes:Consumer:PermitirIntegracaoLocal"] = "false",
                ["Notificacoes:Consumer:PermitirIntegracaoAws"] = "false",
                ["Notificacoes:Email:Provedor"] = "Simulado",
                ["Notificacoes:Email:PermitirEnvioReal"] = "false",
                ["Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos"] = "40",
                ["Notificacoes:Consumer:RenovarVisibilidadeE2e"] = "true"
            }).Build();

        var ambiente = new Mock<IHostEnvironment>();
        ambiente.SetupGet(x => x.EnvironmentName).Returns(Environments.Development);

        var processor = new NotificacaoConsumerProcessor(
            store.Object, email.Object, controle.Object);
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(processor)
            .BuildServiceProvider();
        using var worker = new Worker(
            sqs.Object,
            services.GetRequiredService<IServiceScopeFactory>(),
            config,
            NullLogger<Worker>.Instance,
            ambiente.Object);

        await worker.StartAsync(CancellationToken.None);
        try
        {
            await envioIniciado.Task.WaitAsync(TimeSpan.FromSeconds(12));
            var requisicao = await renovacaoTentada.Task.WaitAsync(
                TimeSpan.FromSeconds(30));
            await envioCancelado.Task.WaitAsync(TimeSpan.FromSeconds(12));
            await segundaRecepcao.Task.WaitAsync(TimeSpan.FromSeconds(12));

            Assert.Equal(30, requisicao.VisibilityTimeout);
            Assert.Equal(mensagem.ReceiptHandle, requisicao.ReceiptHandle);
            Assert.Equal(config["Sqs:QueueUrl"], requisicao.QueueUrl);

            sqs.Verify(x => x.ChangeMessageVisibilityAsync(
                It.IsAny<ChangeMessageVisibilityRequest>(),
                It.IsAny<CancellationToken>()), Times.Once);
            sqs.Verify(x => x.DeleteMessageAsync(
                It.IsAny<DeleteMessageRequest>(),
                It.IsAny<CancellationToken>()), Times.Never);

            email.Verify(x => x.EnviarAsync(
                It.IsAny<SolicitacaoEnvioEmail>(),
                It.IsAny<CancellationToken>()), Times.Once);
            controle.Verify(x => x.MarcarInicioEnvioAsync(
                eventoId, reservaId, It.IsAny<CancellationToken>()), Times.Once);
            controle.Verify(x => x.ConfirmarEnvioAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
            store.Verify(x => x.RegistrarProcessamentoAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()), Times.Never);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
