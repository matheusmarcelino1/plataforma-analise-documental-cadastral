using System.Text.Json;
using AnaliseDocumental.Application.Abstractions.Notificacoes;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Notificacoes.Events;
using AnaliseDocumental.Application.Notificacoes.Services;
using Moq;
using Xunit;

namespace AnaliseDocumental.Application.Tests.Notificacoes;

public sealed class OutboxPublisherServiceTests
{
    [Fact]
    public async Task NaoDevePublicarQuandoNaoExistemEventosPendentes()
    {
        var outbox = new Mock<IOutboxNotificacaoRepository>();
        var publisher = new Mock<INotificacaoPublisher>();

        outbox
            .Setup(x => x.ReservarProximaAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((OutboxNotificacaoReservada?)null);

        var service = new OutboxPublisherService(
            outbox.Object,
            publisher.Object);

        var resultado = await service.ProcessarProximaAsync();

        Assert.False(resultado);

        publisher.Verify(
            x => x.PublicarAsync(
                It.IsAny<NotificacaoAnaliseConcluida>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DevePublicarEConfirmarEventoComSucesso()
    {
        var outbox = new Mock<IOutboxNotificacaoRepository>();
        var publisher = new Mock<INotificacaoPublisher>();
        var reservada = CriarReserva();

        outbox
            .Setup(x => x.ReservarProximaAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservada);

        publisher
            .Setup(x => x.PublicarAsync(
                It.IsAny<NotificacaoAnaliseConcluida>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        outbox
            .Setup(x => x.ConfirmarPublicacaoAsync(
                reservada.Id,
                reservada.TokenReserva,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new OutboxPublisherService(
            outbox.Object,
            publisher.Object);

        var resultado = await service.ProcessarProximaAsync();

        Assert.True(resultado);

        publisher.Verify(
            x => x.PublicarAsync(
                It.Is<NotificacaoAnaliseConcluida>(
                    n => n.EventoId == reservada.EventoId &&
                         n.AnaliseId == reservada.AnaliseId),
                It.IsAny<CancellationToken>()),
            Times.Once);

        outbox.Verify(
            x => x.ConfirmarPublicacaoAsync(
                reservada.Id,
                reservada.TokenReserva,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeveRegistrarFalhaQuandoSqsEstiverIndisponivel()
    {
        var outbox = new Mock<IOutboxNotificacaoRepository>();
        var publisher = new Mock<INotificacaoPublisher>();
        var reservada = CriarReserva();

        outbox
            .Setup(x => x.ReservarProximaAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservada);

        publisher
            .Setup(x => x.PublicarAsync(
                It.IsAny<NotificacaoAnaliseConcluida>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(
                new InvalidOperationException("SQS indisponivel"));

        outbox
            .Setup(x => x.RegistrarFalhaAsync(
                reservada.Id,
                reservada.TokenReserva,
                reservada.Tentativas,
                "InvalidOperationException",
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new OutboxPublisherService(
            outbox.Object,
            publisher.Object);

        var resultado = await service.ProcessarProximaAsync();

        Assert.False(resultado);

        outbox.Verify(
            x => x.RegistrarFalhaAsync(
                reservada.Id,
                reservada.TokenReserva,
                reservada.Tentativas,
                "InvalidOperationException",
                It.IsAny<CancellationToken>()),
            Times.Once);

        outbox.Verify(
            x => x.ConfirmarPublicacaoAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static OutboxNotificacaoReservada CriarReserva()
    {
        var evento = new NotificacaoAnaliseConcluida(
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTime.UtcNow);

        var json = JsonSerializer.Serialize(
            evento,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

        return new OutboxNotificacaoReservada(
            "evento-teste",
            "token-teste",
            nameof(NotificacaoAnaliseConcluida),
            json,
            evento.EventoId,
            evento.AnaliseId,
            1);
    }
}
