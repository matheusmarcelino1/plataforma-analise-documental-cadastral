using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoConsumerMessageIdTests
{
    [Fact]
    public async Task ProcessarAsync_DeveEncaminharMessageIdParaControle()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();
        var tokenReserva = Guid.NewGuid();

        const string messageId = "ses-message-id-123";

        var mensagem = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });

        var store = new Mock<INotificacaoConsumerStore>();

        store.Setup(x => x.JaProcessadoAsync(
                eventoId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        store.Setup(x => x.ObterDestinatarioDaAnaliseConcluidaAsync(
                analiseId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("teste@example.com");

        store.Setup(x => x.RegistrarProcessamentoAsync(
                eventoId,
                analiseId,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var controle = new Mock<IControleEnvioNotificacaoStore>();

        controle.Setup(x => x.TentarReservarAsync(
                eventoId,
                analiseId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoReservaEnvio(
                SituacaoReservaEnvio.Reservada,
                tokenReserva));

        controle.Setup(x => x.MarcarInicioEnvioAsync(
                eventoId,
                tokenReserva,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        controle.Setup(x => x.ConfirmarEnvioAsync(
                eventoId,
                tokenReserva,
                messageId,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var email = new Mock<IEmailNotificacaoSender>();

        email.Setup(x => x.EnviarAsync(
                It.Is<SolicitacaoEnvioEmail>(s =>
                    s.EventoId == eventoId &&
                    s.AnaliseId == analiseId &&
                    s.Destinatario == "teste@example.com"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(messageId);

        var processor = new NotificacaoConsumerProcessor(
            store.Object,
            email.Object,
            controle.Object);

        var resultado = await processor.ProcessarAsync(
            mensagem,
            CancellationToken.None);

        Assert.Equal(
            ResultadoProcessamentoNotificacao.Processado,
            resultado);

        controle.Verify(x => x.ConfirmarEnvioAsync(
            eventoId,
            tokenReserva,
            messageId,
            It.IsAny<CancellationToken>()),
            Times.Once);

        email.Verify(x => x.EnviarAsync(
            It.IsAny<SolicitacaoEnvioEmail>(),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
