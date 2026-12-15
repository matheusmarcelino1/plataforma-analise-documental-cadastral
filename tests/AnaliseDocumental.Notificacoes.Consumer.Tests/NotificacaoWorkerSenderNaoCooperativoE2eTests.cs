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

public sealed class NotificacaoWorkerSenderNaoCooperativoE2eTests
{
    private static async Task<ReceiveMessageResponse> AguardarEncerramentoAsync(
        CancellationToken token)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new ReceiveMessageResponse();
    }

    [Fact]
    public async Task FalhaRenovacao_SenderIgnoraCancelamento_NaoConfirmaMensagemSqs()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();
        var tokenReserva = Guid.NewGuid();
        var corpo = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });
        var mensagem = new Message
        {
            MessageId = Guid.NewGuid().ToString("D"),
            ReceiptHandle = "receipt-handle-sender-naocooperativo",
            Body = corpo
        };

        var envioComecou = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelamentoObservado = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var liberarEnvio = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var tentativaRenovacao = new TaskCompletionSource<ChangeMessageVisibilityRequest>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var segundaRecepcao = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var store = new Mock<INotificacaoConsumerStore>();
        store.Setup(x => x.JaProcessadoAsync(
                eventoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        store.Setup(x => x.ObterDestinatarioDaAnaliseConcluidaAsync(
                analiseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("teste@example.com");
        // Este mock deliberadamente ignora o token cancelado. Isso caracteriza
        // a possibilidade de um provedor/banco concluir operacoes tardias.
        store.Setup(x => x.RegistrarProcessamentoAsync(
                eventoId, analiseId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var controle = new Mock<IControleEnvioNotificacaoStore>();
        controle.Setup(x => x.TentarReservarAsync(
                eventoId, analiseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoReservaEnvio(
                SituacaoReservaEnvio.Reservada, tokenReserva));
        controle.Setup(x => x.MarcarInicioEnvioAsync(
                eventoId, tokenReserva, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        controle.Setup(x => x.ConfirmarEnvioAsync(
                eventoId, tokenReserva, It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var email = new Mock<IEmailNotificacaoSender>();
        email.Setup(x => x.EnviarAsync(
                It.IsAny<SolicitacaoEnvioEmail>(), It.IsAny<CancellationToken>()))
            .Returns((SolicitacaoEnvioEmail _, CancellationToken token) =>
            {
                envioComecou.TrySetResult(true);
                token.Register(() => cancelamentoObservado.TrySetResult(true));
                // Ignora intencionalmente CancellationToken ate a liberacao.
                return liberarEnvio.Task;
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
                return AguardarEncerramentoAsync(token);
            });
        sqs.Setup(x => x.ChangeMessageVisibilityAsync(
                It.IsAny<ChangeMessageVisibilityRequest>(),
                It.IsAny<CancellationToken>()))
            .Callback<ChangeMessageVisibilityRequest, CancellationToken>(
                (requisicao, _) => tentativaRenovacao.TrySetResult(requisicao))
            .ThrowsAsync(new InvalidOperationException(
                "Falha artificial no ChangeMessageVisibilityAsync."));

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
        ambiente.SetupGet(x => x.EnvironmentName)
            .Returns(Environments.Development);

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
            await envioComecou.Task.WaitAsync(TimeSpan.FromSeconds(12));
            var requisicao = await tentativaRenovacao.Task.WaitAsync(
                TimeSpan.FromSeconds(30));
            await cancelamentoObservado.Task.WaitAsync(TimeSpan.FromSeconds(12));
            // O envio ignora o cancelamento e retorna sucesso posteriormente.
            liberarEnvio.TrySetResult(null);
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

            // A barreira apos EnviarAsync bloqueia a persistencia tardia,
            // mesmo quando o sender ignora o cancelamento. O envio externo
            // ainda pode ter sido aceito; EnvioIniciado exige conciliacao.
            controle.Verify(x => x.ConfirmarEnvioAsync(
                eventoId, tokenReserva, It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
            controle.Verify(x => x.LiberarReservaAntesDoEnvioAsync(
                eventoId, tokenReserva,
                It.IsAny<CancellationToken>()), Times.Never);
            store.Verify(x => x.RegistrarProcessamentoAsync(
                eventoId, analiseId,
                It.IsAny<CancellationToken>()), Times.Never);
        }
        finally
        {
            liberarEnvio.TrySetResult(null);
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
