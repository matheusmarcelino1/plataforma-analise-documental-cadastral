using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class EmailNotificacaoSesSenderSegurancaTests
{
    private const string Email =
        "homologacao@example.invalid";

    private const string OutroEmail =
        "outro@example.invalid";

    private static EmailNotificacaoSesSender CriarSender(
        IAmazonSimpleEmailServiceV2 cliente,
        string? remetente,
        string? autorizado)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Notificacoes:Email:Remetente"] =
                        remetente
                })
            .Build();

        return new EmailNotificacaoSesSender(
            cliente,
            configuration,
            NullLogger<EmailNotificacaoSesSender>.Instance,
            autorizado);
    }

    [Fact]
    public async Task EnderecoAutorizado_DeveEnviarUmaVez()
    {
        var cliente =
            new Mock<IAmazonSimpleEmailServiceV2>(
                MockBehavior.Strict);

        SendEmailRequest? capturada = null;

        cliente.Setup(x => x.SendEmailAsync(
                It.IsAny<SendEmailRequest>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendEmailRequest, CancellationToken>(
                (request, token) => capturada = request)
            .ReturnsAsync(new SendEmailResponse
            {
                HttpStatusCode = HttpStatusCode.OK,
                MessageId = "mensagem-ficticia-001"
            });

        var sender = CriarSender(
            cliente.Object,
            Email,
            Email);

        var solicitacao = new SolicitacaoEnvioEmail(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Email);

        using var cts = new CancellationTokenSource();

        var resultado = await sender.EnviarAsync(
            solicitacao,
            cts.Token);

        Assert.Equal("mensagem-ficticia-001", resultado);

        Assert.NotNull(capturada);
        Assert.Equal(Email, capturada!.FromEmailAddress);

        Assert.Equal(
            Email,
            Assert.Single(capturada.Destination.ToAddresses));

        cliente.Verify(
            x => x.SendEmailAsync(
                It.IsAny<SendEmailRequest>(),
                cts.Token),
            Times.Once);

        cliente.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(Email, Email, null)]
    [InlineData(Email, Email, "")]
    [InlineData(OutroEmail, Email, Email)]
    [InlineData(Email, OutroEmail, Email)]
    [InlineData(Email, "Homologacao@example.invalid", Email)]
    [InlineData("invalido", "invalido", "invalido")]
    public async Task EnderecoNaoAutorizado_NaoDeveChamarSes(
        string remetente,
        string destinatario,
        string? autorizado)
    {
        var cliente =
            new Mock<IAmazonSimpleEmailServiceV2>(
                MockBehavior.Strict);

        var sender = CriarSender(
            cliente.Object,
            remetente,
            autorizado);

        var solicitacao = new SolicitacaoEnvioEmail(
            Guid.NewGuid(),
            Guid.NewGuid(),
            destinatario);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.EnviarAsync(
                solicitacao,
                CancellationToken.None));

        cliente.Verify(
            x => x.SendEmailAsync(
                It.IsAny<SendEmailRequest>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        cliente.VerifyNoOtherCalls();
    }
}
