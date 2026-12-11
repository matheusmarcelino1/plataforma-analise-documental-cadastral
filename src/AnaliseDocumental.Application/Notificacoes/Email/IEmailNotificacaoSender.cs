namespace AnaliseDocumental.Application.Notificacoes.Email;

public sealed record SolicitacaoEnvioEmail(
    Guid EventoId,
    Guid AnaliseId,
    string Destinatario);

public interface IEmailNotificacaoSender
{
    Task<string?> EnviarAsync(
        SolicitacaoEnvioEmail solicitacao,
        CancellationToken cancellationToken);
}
