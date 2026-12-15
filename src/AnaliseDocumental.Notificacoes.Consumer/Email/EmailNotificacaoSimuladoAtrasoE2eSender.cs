using System;
using System.Threading;
using System.Threading.Tasks;
using AnaliseDocumental.Application.Notificacoes.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;

namespace AnaliseDocumental.Notificacoes.Consumer.Email;

/// <summary>
/// Exclusivo de testes E2E locais. Jamais usa AWS/SES real.
/// O delay de 40 segundos permite exercitar o VisibilityTimeout SQS de 30s.
/// </summary>
public sealed class EmailNotificacaoSimuladoAtrasoE2eSender : IEmailNotificacaoSender
{
    private const int AtrasoObrigatorioSegundos = 40;
    private const string ChaveAtraso = "Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos";
    private const string MongoLocal = "mongodb://127.0.0.1:27017/?replicaSet=rs0";
    private const string SqsLocal = "http://127.0.0.1:9324";

    private readonly ILogger<EmailNotificacaoSimuladoAtrasoE2eSender> _logger;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _ambiente;

    public EmailNotificacaoSimuladoAtrasoE2eSender(
        ILogger<EmailNotificacaoSimuladoAtrasoE2eSender> logger,
        IConfiguration configuration,
        IHostEnvironment ambiente)
    {
        _logger = logger;
        _configuration = configuration;
        _ambiente = ambiente;
    }

    public static bool Permite(IConfiguration config, IHostEnvironment ambiente)
    {
        if (!ambiente.IsDevelopment() ||
            config.GetValue<int>(ChaveAtraso) != AtrasoObrigatorioSegundos ||
            !config.GetValue<bool>("Notificacoes:Consumer:PermitirIntegracaoE2e") ||
            config.GetValue<bool>("Notificacoes:Consumer:PermitirIntegracaoAws") ||
            config.GetValue<bool>("Notificacoes:Consumer:PermitirIntegracaoLocal") ||
            config.GetValue<bool>("Notificacoes:Email:PermitirEnvioReal") ||
            !string.Equals(config["Notificacoes:Email:Provedor"], "Simulado", StringComparison.Ordinal) ||
            !string.Equals(config["MongoDb:ConnectionString"], MongoLocal, StringComparison.Ordinal) ||
            !string.Equals(config["Sqs:ServiceUrl"], SqsLocal, StringComparison.Ordinal))
        {
            return false;
        }

        var banco = config["MongoDb:DatabaseName"] ?? string.Empty;
        var correspondencia = Regex.Match(
            banco,
            @"^analise_documental_e2e_([0-9a-f]{12})$",
            RegexOptions.CultureInvariant);
        if (!correspondencia.Success)
            return false;

        if (!Uri.TryCreate(config["Sqs:QueueUrl"], UriKind.Absolute, out var fila) ||
            !string.Equals(fila.Scheme, "http", StringComparison.Ordinal) ||
            (fila.Host != "localhost" && fila.Host != "127.0.0.1") ||
            fila.Port != 9324 ||
            fila.UserInfo.Length != 0 ||
            fila.Query.Length != 0 ||
            fila.Fragment.Length != 0)
        {
            return false;
        }

        return Regex.IsMatch(
            fila.AbsolutePath,
            @"^/000000000000/ad-e2e-notificacoes-" +
                correspondencia.Groups[1].Value + @"-[0-9a-f]{8}$",
            RegexOptions.CultureInvariant);
    }

    public async Task<string?> EnviarAsync(
        SolicitacaoEnvioEmail solicitacao,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(solicitacao);

        if (!Permite(_configuration, _ambiente))
            throw new InvalidOperationException("Atraso de email simulado permitido somente no cenario E2E local autorizado.");

        if (solicitacao.EventoId == Guid.Empty ||
            solicitacao.AnaliseId == Guid.Empty ||
            string.IsNullOrWhiteSpace(solicitacao.Destinatario))
            throw new ArgumentException("Solicitacao de email invalida.", nameof(solicitacao));

        _logger.LogInformation(
            "ATRASO E2E EMAIL SIMULADO INICIADO: AnaliseId={AnaliseId}, EventoId={EventoId}, Segundos={Segundos}.",
            solicitacao.AnaliseId, solicitacao.EventoId, AtrasoObrigatorioSegundos);

        await Task.Delay(TimeSpan.FromSeconds(AtrasoObrigatorioSegundos), cancellationToken);

        // Mesma evidencia de envio simulado do sender padrao, sem chamar AWS/SES.
        _logger.LogInformation(
            "EMAIL SIMULADO: AnaliseId={AnaliseId}, EventoId={EventoId}.",
            solicitacao.AnaliseId, solicitacao.EventoId);
        return null;
    }
}
