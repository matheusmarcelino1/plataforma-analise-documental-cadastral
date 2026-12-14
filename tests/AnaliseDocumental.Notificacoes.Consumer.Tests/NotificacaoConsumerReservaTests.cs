using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoConsumerReservaTests
{
    private static string CriarMensagem()
    {
        return JsonSerializer.Serialize(new
        {
            eventoId = Guid.NewGuid(),
            analiseId = Guid.NewGuid(),
            dataConclusaoUtc = DateTime.UtcNow
        });
    }

    [Fact]
    public async Task ReservaJaConcluida_NaoDeveEnviarNovamente()
    {
        var controle = new ControleFalso
        {
            Situacao = SituacaoReservaEnvio.JaConcluida
        };

        var store = new StoreFalso();
        var sender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        var resultado = await processor.ProcessarAsync(
            CriarMensagem(), CancellationToken.None);

        Assert.Equal(
            ResultadoProcessamentoNotificacao.JaProcessado,
            resultado);

        Assert.Equal(0, sender.Envios);
        Assert.Equal(0, controle.Confirmacoes);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task ConciliacaoEncerradaIndeterminada_NaoDeveReenviar()
    {
        var controle = new ControleFalso
        {
            Situacao = SituacaoReservaEnvio.EncerradaIndeterminada
        };

        var store = new StoreFalso();
        var sender = new EmailSenderFalso();

        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        var resultado = await processor.ProcessarAsync(
            CriarMensagem(),
            CancellationToken.None);

        Assert.Equal(
            ResultadoProcessamentoNotificacao.EncerradaIndeterminada,
            resultado);

        Assert.Equal(0, sender.Envios);
        Assert.Equal(0, controle.Inicios);
        Assert.Equal(0, controle.Confirmacoes);
        Assert.Equal(0, controle.Liberacoes);
        Assert.Equal(0, store.Registros);
    }

    [Theory]
    [InlineData(SituacaoReservaEnvio.EmProcessamento)]
    [InlineData(SituacaoReservaEnvio.RequerConciliacao)]
    public async Task ReservaIndisponivel_NaoDeveEnviar(
        SituacaoReservaEnvio situacao)
    {
        var controle = new ControleFalso
        {
            Situacao = situacao
        };

        var store = new StoreFalso();
        var sender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(), CancellationToken.None));

        Assert.Equal(0, sender.Envios);
        Assert.Equal(0, controle.Inicios);
        Assert.Equal(0, controle.Confirmacoes);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task SemDestinatario_DeveLiberarReserva()
    {
        var controle = new ControleFalso();
        var store = new StoreFalso { Destinatario = null };
        var sender = new EmailSenderFalso();

        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(), CancellationToken.None));

        Assert.Equal(1, controle.Liberacoes);
        Assert.Equal(0, controle.Inicios);
        Assert.Equal(0, sender.Envios);
    }

    [Fact]
    public async Task FalhaNoEnvio_NaoDeveConfirmar()
    {
        var controle = new ControleFalso();
        var store = new StoreFalso();
        var sender = new EmailSenderFalso { Falhar = true };

        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(), CancellationToken.None));

        Assert.Equal(1, controle.Inicios);
        Assert.Equal(1, sender.Envios);
        Assert.Equal(0, controle.Confirmacoes);
        Assert.Equal(0, controle.Liberacoes);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task FalhaNaConfirmacao_NaoDeveRegistrarProcessamento()
    {
        var controle = new ControleFalso
        {
            FalharConfirmacao = true
        };

        var store = new StoreFalso();
        var sender = new EmailSenderFalso();

        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(), CancellationToken.None));

        Assert.Equal(1, sender.Envios);
        Assert.Equal(1, controle.Confirmacoes);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task ReservaValida_DeveEnviarConfirmarERegistrar()
    {
        var controle = new ControleFalso();
        var store = new StoreFalso();
        var sender = new EmailSenderFalso();

        var processor = new NotificacaoConsumerProcessor(
            store, sender, controle);

        var resultado = await processor.ProcessarAsync(
            CriarMensagem(), CancellationToken.None);

        Assert.Equal(
            ResultadoProcessamentoNotificacao.Processado,
            resultado);

        Assert.Equal(1, controle.Inicios);
        Assert.Equal(1, sender.Envios);
        Assert.Equal(1, controle.Confirmacoes);
        Assert.Equal(1, store.Registros);
        Assert.Equal(0, controle.Liberacoes);
    }

    private sealed class StoreFalso : INotificacaoConsumerStore
    {
        public string? Destinatario { get; set; } =
            "teste@example.com";

        public int Registros { get; private set; }

        public Task<bool> JaProcessadoAsync(
            Guid eventoId,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(false);
        }

        public Task<string?> ObterDestinatarioDaAnaliseConcluidaAsync(
            Guid analiseId,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Destinatario);
        }

        public Task RegistrarProcessamentoAsync(
            Guid eventoId,
            Guid analiseId,
            CancellationToken cancellationToken)
        {
            Registros++;
            return Task.CompletedTask;
        }
    }

    private sealed class EmailSenderFalso : IEmailNotificacaoSender
    {
        public bool Falhar { get; set; }
        public int Envios { get; private set; }

        public Task<string?> EnviarAsync(
            SolicitacaoEnvioEmail solicitacao,
            CancellationToken cancellationToken)
        {
            Envios++;

            if (Falhar)
            {
                return Task.FromException<string?>(
                    new InvalidOperationException(
                        "Falha simulada no envio."));
            }

            return Task.FromResult<string?>(null);
        }
    }

    private sealed class ControleFalso
        : IControleEnvioNotificacaoStore
    {
        public SituacaoReservaEnvio Situacao { get; set; } =
            SituacaoReservaEnvio.Reservada;

        public bool FalharConfirmacao { get; set; }

        public int Inicios { get; private set; }
        public int Confirmacoes { get; private set; }
        public int Liberacoes { get; private set; }

        public Task<ResultadoReservaEnvio> TentarReservarAsync(
            Guid eventoId,
            Guid analiseId,
            CancellationToken cancellationToken)
        {
            Guid? token = Situacao == SituacaoReservaEnvio.Reservada
                ? Guid.NewGuid()
                : null;

            return Task.FromResult(
                new ResultadoReservaEnvio(Situacao, token));
        }

        public Task MarcarInicioEnvioAsync(
            Guid eventoId,
            Guid tokenReserva,
            CancellationToken cancellationToken)
        {
            Inicios++;
            return Task.CompletedTask;
        }

        public Task ConfirmarEnvioAsync(
            Guid eventoId,
            Guid tokenReserva,
            string? identificadorProvedor,
            CancellationToken cancellationToken)
        {
            Confirmacoes++;

            if (FalharConfirmacao)
            {
                return Task.FromException(
                    new InvalidOperationException(
                        "Falha simulada na confirmacao."));
            }

            return Task.CompletedTask;
        }

        public Task LiberarReservaAntesDoEnvioAsync(
            Guid eventoId,
            Guid tokenReserva,
            CancellationToken cancellationToken)
        {
            Liberacoes++;
            return Task.CompletedTask;
        }
    }
}
