using System.Net;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class EmailNotificacaoSesSenderTests
{
    private static SolicitacaoEnvioEmail CriarSolicitacao()
    {
        return new SolicitacaoEnvioEmail(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "destinatario@example.com");
    }

    private static EmailNotificacaoSesSender CriarSender(
        IAmazonSimpleEmailServiceV2 cliente,
        string? remetente = "destinatario@example.com")
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Notificacoes:Email:Remetente"] = remetente
                })
            .Build();

        return new EmailNotificacaoSesSender(
            cliente,
            configuracao,
            NullLogger<EmailNotificacaoSesSender>.Instance,
            "destinatario@example.com");
    }

    [Fact]
    public async Task EnviarAsync_RespostaConfirmada_EnviaUmaVez()
    {
        var cliente = new Mock<IAmazonSimpleEmailServiceV2>();

        SendEmailRequest? requisicaoCapturada = null;

        cliente.Setup(x => x.SendEmailAsync(
                It.IsAny<SendEmailRequest>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendEmailRequest, CancellationToken>(
                (requisicao, _) => requisicaoCapturada = requisicao)
            .ReturnsAsync(new SendEmailResponse
            {
                HttpStatusCode = HttpStatusCode.OK,
                MessageId = "ses-teste-001"
            });

        var sender = CriarSender(cliente.Object);
        var solicitacao = CriarSolicitacao();

        var identificador = await sender.EnviarAsync(
            solicitacao,
            CancellationToken.None);

        Assert.Equal("ses-teste-001", identificador);

        Assert.NotNull(requisicaoCapturada);

        Assert.Equal(
            "destinatario@example.com",
            requisicaoCapturada.FromEmailAddress);

        Assert.Equal(
            "destinatario@example.com",
            Assert.Single(
                requisicaoCapturada.Destination.ToAddresses));

        Assert.Contains(
            solicitacao.AnaliseId.ToString(),
            requisicaoCapturada.Content.Simple.Body.Text.Data);

        cliente.Verify(x => x.SendEmailAsync(
            It.IsAny<SendEmailRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task EnviarAsync_SemRemetente_NaoChamaSes()
    {
        var cliente = new Mock<IAmazonSimpleEmailServiceV2>();

        var sender = CriarSender(
            cliente.Object,
            remetente: null);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.EnviarAsync(
                CriarSolicitacao(),
                CancellationToken.None));

        cliente.Verify(x => x.SendEmailAsync(
            It.IsAny<SendEmailRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task EnviarAsync_SemConfirmacao_PropagaFalha()
    {
        var cliente = new Mock<IAmazonSimpleEmailServiceV2>();

        cliente.Setup(x => x.SendEmailAsync(
                It.IsAny<SendEmailRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SendEmailResponse
            {
                HttpStatusCode = HttpStatusCode.OK,
                MessageId = null
            });

        var sender = CriarSender(cliente.Object);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.EnviarAsync(
                CriarSolicitacao(),
                CancellationToken.None));

        cliente.Verify(x => x.SendEmailAsync(
            It.IsAny<SendEmailRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task EnviarAsync_Timeout_PropagaSemRepetir()
    {
        var cliente = new Mock<IAmazonSimpleEmailServiceV2>();

        cliente.Setup(x => x.SendEmailAsync(
                It.IsAny<SendEmailRequest>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException(
                "Resultado do envio desconhecido."));

        var sender = CriarSender(cliente.Object);

        await Assert.ThrowsAsync<TimeoutException>(
            () => sender.EnviarAsync(
                CriarSolicitacao(),
                CancellationToken.None));

        cliente.Verify(x => x.SendEmailAsync(
            It.IsAny<SendEmailRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
