using AnaliseDocumental.Application.Notificacoes.Email;

namespace AnaliseDocumental.Notificacoes.Consumer.Email;

public sealed class EmailNotificacaoSimuladoSender : IEmailNotificacaoSender
{
    private readonly ILogger<EmailNotificacaoSimuladoSender> _logger;

    public EmailNotificacaoSimuladoSender(
        ILogger<EmailNotificacaoSimuladoSender> logger)
    {
        _logger = logger;
    }

    public Task<string?> EnviarAsync(
        SolicitacaoEnvioEmail solicitacao,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(solicitacao);

        if (solicitacao.EventoId == Guid.Empty ||
            solicitacao.AnaliseId == Guid.Empty ||
            string.IsNullOrWhiteSpace(solicitacao.Destinatario))
        {
            throw new ArgumentException(
                "Solicitacao de email invalida.",
                nameof(solicitacao));
        }

        // Simulacao: nenhuma chamada ao Amazon SES e realizada.
        _logger.LogInformation(
            "EMAIL SIMULADO: AnaliseId={AnaliseId}, EventoId={EventoId}.",
            solicitacao.AnaliseId,
            solicitacao.EventoId);

        return Task.FromResult<string?>(null);
    }
}
