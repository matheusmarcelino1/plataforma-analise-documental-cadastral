using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Application.Notificacoes.Events;
using AnaliseDocumental.Infrastructure.Messaging.Sqs;
using Moq;
using Xunit;

namespace AnaliseDocumental.Infrastructure.Tests.Messaging.Sqs;

public sealed class SqsNotificacaoPublisherTests
{
    private const string QueueUrl =
        "https://sqs.us-east-1.amazonaws.com/123456789012/notificacoes-teste";

    [Fact]
    public async Task DevePublicarNotificacaoNoSqs()
    {
        var sqsMock = new Mock<IAmazonSQS>();
        SendMessageRequest? requisicao = null;

        sqsMock
            .Setup(x => x.SendMessageAsync(
                It.IsAny<SendMessageRequest>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendMessageRequest, CancellationToken>(
                (request, _) => requisicao = request)
            .ReturnsAsync(new SendMessageResponse
            {
                MessageId = "mensagem-teste-001"
            });

        var publisher = new SqsNotificacaoPublisher(
            sqsMock.Object,
            QueueUrl);

        var notificacao = CriarNotificacao();

        await publisher.PublicarAsync(notificacao);

        Assert.NotNull(requisicao);
        Assert.Equal(QueueUrl, requisicao.QueueUrl);

        using var json = JsonDocument.Parse(
            requisicao.MessageBody);

        var root = json.RootElement;

        Assert.Equal(
            notificacao.EventoId.ToString(),
            root.GetProperty("eventoId").GetString());

        Assert.Equal(
            notificacao.AnaliseId.ToString(),
            root.GetProperty("analiseId").GetString());

        Assert.Equal(
            notificacao.DataConclusaoUtc,
            root.GetProperty("dataConclusaoUtc").GetDateTime());

        Assert.Equal(3, root.EnumerateObject().Count());

        sqsMock.Verify(x => x.SendMessageAsync(
            It.IsAny<SendMessageRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task NaoDevePublicarComEventoIdVazio()
    {
        var sqsMock = new Mock<IAmazonSQS>();

        var publisher = new SqsNotificacaoPublisher(
            sqsMock.Object,
            QueueUrl);

        var notificacao = CriarNotificacao() with
        {
            EventoId = Guid.Empty
        };

        await Assert.ThrowsAsync<ArgumentException>(
            () => publisher.PublicarAsync(notificacao));

        sqsMock.Verify(x => x.SendMessageAsync(
            It.IsAny<SendMessageRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task NaoDevePublicarComAnaliseIdVazio()
    {
        var sqsMock = new Mock<IAmazonSQS>();

        var publisher = new SqsNotificacaoPublisher(
            sqsMock.Object,
            QueueUrl);

        var notificacao = CriarNotificacao() with
        {
            AnaliseId = Guid.Empty
        };

        await Assert.ThrowsAsync<ArgumentException>(
            () => publisher.PublicarAsync(notificacao));

        sqsMock.Verify(x => x.SendMessageAsync(
            It.IsAny<SendMessageRequest>(),
            It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DeveFalharQuandoSqsNaoRetornarMessageId()
    {
        var sqsMock = new Mock<IAmazonSQS>();

        sqsMock
            .Setup(x => x.SendMessageAsync(
                It.IsAny<SendMessageRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SendMessageResponse
            {
                MessageId = string.Empty
            });

        var publisher = new SqsNotificacaoPublisher(
            sqsMock.Object,
            QueueUrl);

        var erro = await Assert.ThrowsAsync<InvalidOperationException>(
            () => publisher.PublicarAsync(CriarNotificacao()));

        Assert.Contains("identificador", erro.Message);
    }

    [Fact]
    public async Task DevePropagarErroQuandoSqsEstiverIndisponivel()
    {
        var sqsMock = new Mock<IAmazonSQS>();

        sqsMock
            .Setup(x => x.SendMessageAsync(
                It.IsAny<SendMessageRequest>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(
                new AmazonSQSException("SQS indisponivel"));

        var publisher = new SqsNotificacaoPublisher(
            sqsMock.Object,
            QueueUrl);

        await Assert.ThrowsAsync<AmazonSQSException>(
            () => publisher.PublicarAsync(CriarNotificacao()));
    }

    private static NotificacaoAnaliseConcluida CriarNotificacao()
    {
        return new NotificacaoAnaliseConcluida(
            Guid.Parse("11111111-1111-4111-8111-111111111111"),
            Guid.Parse("22222222-2222-4222-8222-222222222222"),
            new DateTime(
                2026, 12, 4, 17, 0, 0,
                DateTimeKind.Utc));
    }
}
