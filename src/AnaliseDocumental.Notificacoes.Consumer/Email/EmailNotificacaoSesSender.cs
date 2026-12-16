using System.Net;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using AnaliseDocumental.Application.Notificacoes.Email;

namespace AnaliseDocumental.Notificacoes.Consumer.Email;

public sealed class EmailNotificacaoSesSender : IEmailNotificacaoSender
{
    private readonly IAmazonSimpleEmailServiceV2 _ses;
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailNotificacaoSesSender> _logger;
    private readonly string? _enderecoAutorizado;

    public EmailNotificacaoSesSender(
        IAmazonSimpleEmailServiceV2 ses,
        IConfiguration configuration,
        ILogger<EmailNotificacaoSesSender> logger,
        string? enderecoAutorizado)
    {
        _ses = ses;
        _configuration = configuration;
        _logger = logger;
        _enderecoAutorizado = enderecoAutorizado;
    }

    public async Task<string?> EnviarAsync(
        SolicitacaoEnvioEmail solicitacao,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitacao);

        cancellationToken.ThrowIfCancellationRequested();

        if (solicitacao.EventoId == Guid.Empty ||
            solicitacao.AnaliseId == Guid.Empty ||
            string.IsNullOrWhiteSpace(solicitacao.Destinatario))
        {
            throw new ArgumentException(
                "Solicitacao de email invalida.",
                nameof(solicitacao));
        }

        var remetente = _configuration["Notificacoes:Email:Remetente"];

        if (string.IsNullOrWhiteSpace(remetente))
        {
            throw new InvalidOperationException(
                "Remetente do Amazon SES nao configurado.");
        }

        var enderecoAutorizado = _enderecoAutorizado;

        global::AnaliseDocumental.Infrastructure.Seguranca
            .CredenciaisAwsHomologacao.ValidarEnderecoSes(
                remetente,
                enderecoAutorizado);

        global::AnaliseDocumental.Infrastructure.Seguranca
            .CredenciaisAwsHomologacao.ValidarDestinatarioSes(
                solicitacao.Destinatario,
                enderecoAutorizado);

        var requisicao = new SendEmailRequest
        {
            FromEmailAddress = remetente,

            Destination = new Destination
            {
                ToAddresses = new List<string>
                {
                    solicitacao.Destinatario
                }
            },

            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content
                    {
                        Charset = "UTF-8",
                        Data = "Analise documental - atualizacao"
                    },

                    Body = new Body
                    {
                        Text = new Content
                        {
                            Charset = "UTF-8",
                            Data =
                                "O processamento da sua analise documental " +
                                "foi concluido.\n\n" +
                                $"Identificador: {solicitacao.AnaliseId}\n\n" +
                                "Esta mensagem foi enviada automaticamente."
                        }
                    }
                }
            }
        };

        // Nao aplicar retry diretamente neste metodo:
        // um timeout pode ocorrer apos o SES aceitar o envio.
        var resposta = await _ses.SendEmailAsync(
            requisicao,
            cancellationToken);

        if (resposta.HttpStatusCode != HttpStatusCode.OK ||
            string.IsNullOrWhiteSpace(resposta.MessageId))
        {
            throw new InvalidOperationException(
                "Amazon SES nao confirmou a aceitacao do email.");
        }

        _logger.LogInformation(
            "Amazon SES aceitou notificacao. " +
            "EventoId={EventoId}, AnaliseId={AnaliseId}, " +
            "MessageId={MessageId}.",
            solicitacao.EventoId,
            solicitacao.AnaliseId,
            resposta.MessageId);

        return resposta.MessageId;
    }
}
