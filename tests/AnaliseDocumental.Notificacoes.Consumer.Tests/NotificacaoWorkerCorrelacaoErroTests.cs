using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoWorkerCorrelacaoErroTests
{
    [Fact]
    public async Task FalhaNoProcessamento_DeveManterIdentificadoresNoLog()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();

        const string sqsMessageId = "sqs-correlacao-teste";
        const string mensagemErro = "Falha simulada de processamento.";

        var corpo = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });

        var sqs = new Mock<IAmazonSQS>();

        sqs.Setup(x => x.ReceiveMessageAsync(
                It.IsAny<ReceiveMessageRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReceiveMessageResponse
            {
                Messages = new List<Message>
                {
                    new()
                    {
                        MessageId = sqsMessageId,
                        Body = corpo,
                        ReceiptHandle = "recibo-ficticio"
                    }
                }
            });

        var store = new Mock<INotificacaoConsumerStore>();

        store.Setup(x => x.JaProcessadoAsync(
                eventoId,
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(
                mensagemErro));

        var email = new Mock<IEmailNotificacaoSender>();
        var controle = new Mock<IControleEnvioNotificacaoStore>();

        using var services = new ServiceCollection()
            .AddSingleton(store.Object)
            .AddSingleton(email.Object)
            .AddSingleton(controle.Object)
            .AddScoped<NotificacaoConsumerProcessor>()
            .BuildServiceProvider();

        var configuration = new Mock<IConfiguration>();

        configuration
            .Setup(x => x[It.IsAny<string>()])
            .Returns("http://localhost/fila-ficticia");

        using var cancellation = new CancellationTokenSource();

        var logger = new LoggerCapturaErro(cancellation);

        var worker = new Worker(
            sqs.Object,
            services.GetRequiredService<IServiceScopeFactory>(),
            configuration.Object,
            logger);

        await worker.StartAsync(cancellation.Token);

        try
        {
            var identificadores = await logger.ErroCapturado.Task
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(
                sqsMessageId,
                identificadores["SqsMessageId"]);

            Assert.Equal(
                eventoId.ToString(),
                identificadores["EventoId"]);

            Assert.Equal(
                analiseId.ToString(),
                identificadores["AnaliseId"]);

            email.Verify(x => x.EnviarAsync(
                It.IsAny<SolicitacaoEnvioEmail>(),
                It.IsAny<CancellationToken>()),
                Times.Never);
        }
        finally
        {
            cancellation.Cancel();
            await worker.StopAsync(CancellationToken.None);
        }
    }

    private sealed class LoggerCapturaErro : ILogger<Worker>
    {
        private readonly CancellationTokenSource _cancellation;

        private readonly List<Dictionary<string, string>> _escopos = [];

        public TaskCompletionSource<Dictionary<string, string>>
            ErroCapturado { get; } = new(
                TaskCreationOptions.RunContinuationsAsynchronously);

        public LoggerCapturaErro(
            CancellationTokenSource cancellation)
        {
            _cancellation = cancellation;
        }

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
        {
            var valores = new Dictionary<string, string>();

            if (state is IEnumerable<KeyValuePair<string, object?>> itens)
            {
                foreach (var item in itens)
                {
                    if (item.Key != "{OriginalFormat}")
                    {
                        valores[item.Key] =
                            item.Value?.ToString() ?? "";
                    }
                }
            }

            _escopos.Add(valores);

            return new EscopoDescartavel(
                () => _escopos.Remove(valores));
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Error ||
                exception?.Message != "Falha simulada de processamento.")
            {
                return;
            }

            var identificadores = new Dictionary<string, string>();

            foreach (var escopo in _escopos)
            {
                foreach (var item in escopo)
                {
                    identificadores[item.Key] = item.Value;
                }
            }

            ErroCapturado.TrySetResult(identificadores);

            _cancellation.Cancel();
        }

        private sealed class EscopoDescartavel : IDisposable
        {
            private readonly Action _aoDescartar;

            public EscopoDescartavel(Action aoDescartar)
            {
                _aoDescartar = aoDescartar;
            }

            public void Dispose()
            {
                _aoDescartar();
            }
        }
    }
}
