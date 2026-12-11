using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class EmailNotificacaoSimuladoSenderTests
{
    private static EmailNotificacaoSimuladoSender CriarSender()
    {
        return new EmailNotificacaoSimuladoSender(
            NullLogger<EmailNotificacaoSimuladoSender>.Instance);
    }

    private static SolicitacaoEnvioEmail CriarSolicitacao()
    {
        return new SolicitacaoEnvioEmail(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "teste@example.com");
    }

    [Fact]
    public async Task EnviarAsync_ComDadosValidos_DeveConcluir()
    {
        var sender = CriarSender();
        var solicitacao = CriarSolicitacao();

        await sender.EnviarAsync(
            solicitacao,
            CancellationToken.None);
    }

    [Theory]
    [InlineData("EventoId")]
    [InlineData("AnaliseId")]
    public async Task EnviarAsync_ComIdentificadorVazio_DeveRejeitar(
        string campo)
    {
        var sender = CriarSender();
        var solicitacao = CriarSolicitacao();

        solicitacao = campo == "EventoId"
            ? solicitacao with { EventoId = Guid.Empty }
            : solicitacao with { AnaliseId = Guid.Empty };

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await sender.EnviarAsync(
                solicitacao,
                CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EnviarAsync_ComDestinatarioInvalido_DeveRejeitar(
        string destinatario)
    {
        var sender = CriarSender();

        var solicitacao = CriarSolicitacao() with
        {
            Destinatario = destinatario
        };

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await sender.EnviarAsync(
                solicitacao,
                CancellationToken.None));
    }

    [Fact]
    public async Task EnviarAsync_ComSolicitacaoNula_DeveRejeitar()
    {
        var sender = CriarSender();

        await Assert.ThrowsAsync<ArgumentNullException>(
            async () => await sender.EnviarAsync(
                null!,
                CancellationToken.None));
    }

    [Fact]
    public async Task EnviarAsync_ComCancelamento_DeveInterromper()
    {
        var sender = CriarSender();
        var solicitacao = CriarSolicitacao();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await sender.EnviarAsync(
                solicitacao,
                cts.Token));
    }
}
