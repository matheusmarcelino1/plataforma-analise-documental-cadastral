using AnaliseDocumental.Application.Notificacoes.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnaliseDocumental.Notificacoes.Consumer.Processamento;

public enum ResultadoProcessamentoNotificacao
{
    Processado,
    JaProcessado,
    EncerradaIndeterminada
}

public interface INotificacaoConsumerStore
{
    Task<bool> JaProcessadoAsync(
        Guid eventoId,
        CancellationToken cancellationToken);

    Task<string?> ObterDestinatarioDaAnaliseConcluidaAsync(
        Guid analiseId,
        CancellationToken cancellationToken);

    Task RegistrarProcessamentoAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken);
}

public sealed class NotificacaoConsumerProcessor
{
    private readonly INotificacaoConsumerStore _store;
    private readonly IEmailNotificacaoSender _emailSender;
    private readonly IControleEnvioNotificacaoStore _controle;
    private readonly ILogger<NotificacaoConsumerProcessor> _logger;

    public NotificacaoConsumerProcessor(
        INotificacaoConsumerStore store,
        IEmailNotificacaoSender emailSender,
        IControleEnvioNotificacaoStore controle,
        ILogger<NotificacaoConsumerProcessor>? logger = null)
    {
        _store = store;
        _emailSender = emailSender;
        _controle = controle;
        _logger = logger ?? NullLogger<NotificacaoConsumerProcessor>.Instance;
    }

    public async Task<ResultadoProcessamentoNotificacao> ProcessarAsync(
        string corpoMensagem,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var evento = NotificacaoAnaliseConcluidaParser.Parse(
            corpoMensagem);

        using var escopo = _logger.BeginScope(
            "EventoId={EventoId} AnaliseId={AnaliseId}",
            evento.EventoId,
            evento.AnaliseId);

        _logger.LogInformation(
            "Processamento da notificacao iniciado.");

        // Compatibilidade com eventos processados antes da nova reserva.
        if (await _store.JaProcessadoAsync(
            evento.EventoId,
            cancellationToken))
        {
            return ResultadoProcessamentoNotificacao.JaProcessado;
        }

        var reserva = await _controle.TentarReservarAsync(
            evento.EventoId,
            evento.AnaliseId,
            cancellationToken);

        if (reserva.Situacao == SituacaoReservaEnvio.JaConcluida)
        {
            return ResultadoProcessamentoNotificacao.JaProcessado;
        }

        if (reserva.Situacao ==
            SituacaoReservaEnvio.EncerradaIndeterminada)
        {
            _logger.LogWarning(
                "Conciliacao encerrada sem comprovacao de envio. Nenhum novo email sera enviado.");

            return ResultadoProcessamentoNotificacao
                .EncerradaIndeterminada;
        }

        if (reserva.Situacao == SituacaoReservaEnvio.EmProcessamento)
        {
            throw new InvalidOperationException(
                "Notificacao ja reservada por outro Consumer.");
        }

        if (reserva.Situacao == SituacaoReservaEnvio.RequerConciliacao)
        {
            throw new NotificacaoRequerConciliacaoException(
                evento.EventoId,
                evento.AnaliseId);
        }

        if (reserva.Situacao != SituacaoReservaEnvio.Reservada ||
            reserva.TokenReserva is null)
        {
            throw new InvalidOperationException(
                "Nao foi possivel obter uma reserva valida.");
        }

        var token = reserva.TokenReserva.Value;

        string destinatario;

        // Antes de iniciar o envio, uma falha permite liberar a reserva.
        try
        {
            destinatario =
                await _store.ObterDestinatarioDaAnaliseConcluidaAsync(
                    evento.AnaliseId,
                    cancellationToken)
                ?? string.Empty;

            if (string.IsNullOrWhiteSpace(destinatario))
            {
                throw new InvalidOperationException(
                    "Analise concluida com destinatario nao encontrada.");
            }
        }
        catch
        {
            await _controle.LiberarReservaAntesDoEnvioAsync(
                evento.EventoId,
                token,
                CancellationToken.None);

            throw;
        }

        // A partir daqui, nunca liberar automaticamente a reserva:
        // o provedor de email pode ter aceitado o envio.
        await _controle.MarcarInicioEnvioAsync(
            evento.EventoId,
            token,
            cancellationToken);

        var identificadorProvedor = await _emailSender.EnviarAsync(
            new SolicitacaoEnvioEmail(
                evento.EventoId,
                evento.AnaliseId,
                destinatario),
            cancellationToken);

        // Se o provedor ignorou o cancelamento, nao confirmar o resultado.
        // O envio pode ter sido aceito: manter EnvioIniciado para conciliacao;
        // nunca liberar a reserva ou reenviar automaticamente.
        cancellationToken.ThrowIfCancellationRequested();

        // Este registro e a fonte principal do estado do envio.
        await _controle.ConfirmarEnvioAsync(
            evento.EventoId,
            token,
            identificadorProvedor: identificadorProvedor,
            cancellationToken);

        // Mantem o registro utilizado nos testes anteriores.
        await _store.RegistrarProcessamentoAsync(
            evento.EventoId,
            evento.AnaliseId,
            cancellationToken);

        return ResultadoProcessamentoNotificacao.Processado;
    }
}
