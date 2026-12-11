using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoConsumerProcessorTests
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
    public async Task ProcessarAsync_ComEventoValido_DeveEnviarERegistrar()
    {
        var store = new StoreFalso();
        var emailSender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(store, emailSender, new ControleFalso());

        var resultado = await processor.ProcessarAsync(
            CriarMensagem(),
            CancellationToken.None);

        Assert.Equal(ResultadoProcessamentoNotificacao.Processado, resultado);
        Assert.Equal(1, emailSender.Tentativas);
        Assert.Equal(1, store.Registros);
        Assert.Equal("teste@example.com", emailSender.UltimaSolicitacao?.Destinatario);
    }

    [Fact]
    public async Task ProcessarAsync_ComEventoDuplicado_NaoDeveReenviar()
    {
        var store = new StoreFalso { JaProcessado = true };
        var emailSender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(store, emailSender, new ControleFalso());

        var resultado = await processor.ProcessarAsync(
            CriarMensagem(),
            CancellationToken.None);

        Assert.Equal(ResultadoProcessamentoNotificacao.JaProcessado, resultado);
        Assert.Equal(0, emailSender.Tentativas);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task ProcessarAsync_SemDestinatario_DeveRejeitar()
    {
        var store = new StoreFalso { Destinatario = null };
        var emailSender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(store, emailSender, new ControleFalso());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(),
                CancellationToken.None));

        Assert.Equal(0, emailSender.Tentativas);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task ProcessarAsync_ComFalhaNoEnvio_NaoDeveRegistrar()
    {
        var store = new StoreFalso();
        var emailSender = new EmailSenderFalso { Falhar = true };
        var processor = new NotificacaoConsumerProcessor(store, emailSender, new ControleFalso());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(),
                CancellationToken.None));

        Assert.Equal(1, emailSender.Tentativas);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task ProcessarAsync_ComMensagemInvalida_NaoDeveEnviar()
    {
        var store = new StoreFalso();
        var emailSender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(store, emailSender, new ControleFalso());

        await Assert.ThrowsAsync<JsonException>(
            () => processor.ProcessarAsync(
                "TESTE_DLQ_INVALIDO",
                CancellationToken.None));

        Assert.Equal(0, emailSender.Tentativas);
        Assert.Equal(0, store.Registros);
    }

    [Fact]
    public async Task ProcessarAsync_ComFalhaNoRegistro_DevePropagarErro()
    {
        var store = new StoreFalso { FalharRegistro = true };
        var emailSender = new EmailSenderFalso();
        var processor = new NotificacaoConsumerProcessor(store, emailSender, new ControleFalso());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.ProcessarAsync(
                CriarMensagem(),
                CancellationToken.None));

        Assert.Equal(1, emailSender.Tentativas);
        Assert.Equal(0, store.Registros);
    }

    private sealed class StoreFalso : INotificacaoConsumerStore
    {
        public bool JaProcessado { get; set; }
        public string? Destinatario { get; set; } = "teste@example.com";
        public bool FalharRegistro { get; set; }
        public int Registros { get; private set; }

        public Task<bool> JaProcessadoAsync(
            Guid eventoId,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(JaProcessado);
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
            if (FalharRegistro)
            {
                throw new InvalidOperationException(
                    "Falha simulada no MongoDB.");
            }

            Registros++;
            return Task.CompletedTask;
        }
    }

    private sealed class EmailSenderFalso : IEmailNotificacaoSender
    {
        public bool Falhar { get; set; }
        public int Tentativas { get; private set; }
        public SolicitacaoEnvioEmail? UltimaSolicitacao { get; private set; }
        public string? IdentificadorRetornado { get; set; }

        public Task<string?> EnviarAsync(
            SolicitacaoEnvioEmail solicitacao,
            CancellationToken cancellationToken)
        {
            Tentativas++;
            UltimaSolicitacao = solicitacao;

            if (Falhar)
            {
                throw new InvalidOperationException(
                    "Falha simulada no envio de email.");
            }

            return Task.FromResult(IdentificadorRetornado);
        }
    }

    private sealed class ControleFalso : IControleEnvioNotificacaoStore
    {
        public string? UltimoIdentificadorProvedor { get; private set; }

        public Task<ResultadoReservaEnvio> TentarReservarAsync(
            Guid eventoId,
            Guid analiseId,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new ResultadoReservaEnvio(
                SituacaoReservaEnvio.Reservada,
                Guid.NewGuid()));
        }

        public Task MarcarInicioEnvioAsync(
            Guid eventoId,
            Guid tokenReserva,
            CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task ConfirmarEnvioAsync(
            Guid eventoId,
            Guid tokenReserva,
            string? identificadorProvedor,
            CancellationToken cancellationToken)
        {
            UltimoIdentificadorProvedor = identificadorProvedor;
            return Task.CompletedTask;
        }

        public Task LiberarReservaAntesDoEnvioAsync(
            Guid eventoId,
            Guid tokenReserva,
            CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
