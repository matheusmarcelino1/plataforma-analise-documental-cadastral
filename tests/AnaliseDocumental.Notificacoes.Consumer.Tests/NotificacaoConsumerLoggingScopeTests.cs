using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoConsumerLoggingScopeTests
{
    [Fact]
    public async Task ProcessarAsync_DeveCriarEscopoComEventoEAnalise()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();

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
            .ReturnsAsync(true);

        var email = new Mock<IEmailNotificacaoSender>();

        var controle = new Mock<IControleEnvioNotificacaoStore>();

        var logger = new LoggerCapturaEscopos();

        var processor = new NotificacaoConsumerProcessor(
            store.Object,
            email.Object,
            controle.Object,
            logger);

        var resultado = await processor.ProcessarAsync(
            mensagem,
            CancellationToken.None);

        Assert.Equal(
            ResultadoProcessamentoNotificacao.JaProcessado,
            resultado);

        Assert.Equal(eventoId, logger.EventoIdCapturado);
        Assert.Equal(analiseId, logger.AnaliseIdCapturado);

        email.Verify(x => x.EnviarAsync(
            It.IsAny<SolicitacaoEnvioEmail>(),
            It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private sealed class LoggerCapturaEscopos
        : ILogger<NotificacaoConsumerProcessor>
    {
        public Guid? EventoIdCapturado { get; private set; }
        public Guid? AnaliseIdCapturado { get; private set; }

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
        {
            if (state is IEnumerable<KeyValuePair<string, object>> valores)
            {
                foreach (var item in valores)
                {
                    if (item.Key == "EventoId" && item.Value is Guid eventoId)
                    {
                        EventoIdCapturado = eventoId;
                    }

                    if (item.Key == "AnaliseId" && item.Value is Guid analiseId)
                    {
                        AnaliseIdCapturado = analiseId;
                    }
                }
            }

            return new EscopoFalso();
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class EscopoFalso : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
