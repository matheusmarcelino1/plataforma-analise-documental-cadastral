using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoConsumerTimeoutSesTests
{
    [Fact]
    public async Task TimeoutAposInicio_DeveImpedirReenvio()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();
        var tokenReserva = Guid.NewGuid();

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

        var controle = new Mock<IControleEnvioNotificacaoStore>();

        var tentativasReserva = 0;

        controle.Setup(x => x.TentarReservarAsync(
                eventoId,
                analiseId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                tentativasReserva++;

                return tentativasReserva == 1
                    ? new ResultadoReservaEnvio(
                        SituacaoReservaEnvio.Reservada,
                        tokenReserva)
                    : new ResultadoReservaEnvio(
                        SituacaoReservaEnvio.RequerConciliacao,
                        null);
            });

        controle.Setup(x => x.MarcarInicioEnvioAsync(
                eventoId,
                tokenReserva,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var email = new Mock<IEmailNotificacaoSender>();

        email.Setup(x => x.EnviarAsync(
                It.IsAny<SolicitacaoEnvioEmail>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException(
                "Resultado do Amazon SES desconhecido."));

        var processor = new NotificacaoConsumerProcessor(
            store.Object,
            email.Object,
            controle.Object);

        // Primeira tentativa: timeout apos iniciar o envio.
        await Assert.ThrowsAsync<TimeoutException>(
            () => processor.ProcessarAsync(
                mensagem,
                CancellationToken.None));

        // Segunda tentativa: deve exigir conciliacao.
        await Assert.ThrowsAsync<NotificacaoRequerConciliacaoException>(
            () => processor.ProcessarAsync(
                mensagem,
                CancellationToken.None));

        // A chamada ao provedor ocorreu somente uma vez.
        email.Verify(x => x.EnviarAsync(
            It.IsAny<SolicitacaoEnvioEmail>(),
            It.IsAny<CancellationToken>()),
            Times.Once);

        // O inicio do envio ocorreu somente uma vez.
        controle.Verify(x => x.MarcarInicioEnvioAsync(
            eventoId,
            tokenReserva,
            It.IsAny<CancellationToken>()),
            Times.Once);

        // Nenhuma confirmacao indevida.
        controle.Verify(x => x.ConfirmarEnvioAsync(
            It.IsAny<Guid>(),
            It.IsAny<Guid>(),
            It.IsAny<string?>(),
            It.IsAny<CancellationToken>()),
            Times.Never);

        // A reserva nao foi liberada apos o inicio.
        controle.Verify(x => x.LiberarReservaAntesDoEnvioAsync(
            It.IsAny<Guid>(),
            It.IsAny<Guid>(),
            It.IsAny<CancellationToken>()),
            Times.Never);

        // Nao registra processamento concluido.
        store.Verify(x => x.RegistrarProcessamentoAsync(
            It.IsAny<Guid>(),
            It.IsAny<Guid>(),
            It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
