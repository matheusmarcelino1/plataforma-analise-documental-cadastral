using System.Text.RegularExpressions;

namespace AnaliseDocumental.Notificacoes.Consumer;

public static class PoliticaExecucaoConsumer
{
    private const string EndpointLocal =
        "http://127.0.0.1:9324";

    public static bool Permite(
        bool desenvolvimento,
        string banco,
        string endpointSqs,
        string fila,
        bool permitirIntegracaoLocal,
        string? provedorEmail,
        bool permitirEnvioReal,
        bool permitirAws = false,
        bool producao = false,
        string? regiaoAws = null,
        string? contaAws = null,
        string? nomeFilaAws = null)
    {
        var sqsLocal = endpointSqs == EndpointLocal;

        var modoTeste =
            banco == "analise_documental_consumo_teste" &&
            sqsLocal &&
            FilaLocalValida(
                fila,
                "analise-documental-notificacoes-consumo-teste") &&
            (string.IsNullOrWhiteSpace(provedorEmail) ||
             string.Equals(
                 provedorEmail.Trim(),
                 "Simulado",
                 StringComparison.OrdinalIgnoreCase)) &&
            !permitirEnvioReal;

        var modoIntegracao =
            desenvolvimento &&
            permitirIntegracaoLocal &&
            banco == "analise_documental" &&
            sqsLocal &&
            FilaLocalValida(
                fila,
                "analise-documental-notificacoes") &&
            string.Equals(
                provedorEmail?.Trim(),
                "Simulado",
                StringComparison.OrdinalIgnoreCase) &&
            !permitirEnvioReal;

        var modoAws =
            producao &&
            !desenvolvimento &&
            permitirAws &&
            !permitirIntegracaoLocal &&
            banco == "analise_documental" &&
            string.Equals(
                provedorEmail?.Trim(),
                "Simulado",
                StringComparison.OrdinalIgnoreCase) &&
            !permitirEnvioReal &&
            FilaAwsValida(
                endpointSqs,
                fila,
                regiaoAws,
                contaAws,
                nomeFilaAws);

        return permitirAws
            ? modoAws
            : modoTeste || modoIntegracao;
    }

    private static bool FilaAwsValida(
        string endpoint,
        string fila,
        string? regiao,
        string? conta,
        string? nomeFila)
    {
        if (string.IsNullOrWhiteSpace(regiao) ||
            string.IsNullOrWhiteSpace(conta) ||
            string.IsNullOrWhiteSpace(nomeFila))
        {
            return false;
        }

        if (!Regex.IsMatch(
                regiao,
                @"^[a-z]{2}-[a-z]+-[0-9]+$",
                RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(
                conta,
                @"^[0-9]{12}$",
                RegexOptions.CultureInvariant) ||
            nomeFila.Length > 80 ||
            !Regex.IsMatch(
                nomeFila,
                @"^[A-Za-z0-9_-]+(?:\.fifo)?$",
                RegexOptions.CultureInvariant))
        {
            return false;
        }

        var endpointEsperado =
            $"https://sqs.{regiao}.amazonaws.com";

        var filaEsperada =
            $"{endpointEsperado}/{conta}/{nomeFila}";

        return string.Equals(
                   endpoint,
                   endpointEsperado,
                   StringComparison.Ordinal) &&
               string.Equals(
                   fila,
                   filaEsperada,
                   StringComparison.Ordinal);
    }
    private static bool FilaLocalValida(
        string valor,
        string nomeFila)
    {
        if (!Uri.TryCreate(
                valor,
                UriKind.Absolute,
                out var uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttp &&
               (uri.Host == "127.0.0.1" ||
                uri.Host == "localhost") &&
               uri.Port == 9324 &&
               uri.AbsolutePath ==
                   "/000000000000/" + nomeFila &&
               string.IsNullOrEmpty(uri.Query) &&
               string.IsNullOrEmpty(uri.Fragment) &&
               string.IsNullOrEmpty(uri.UserInfo);
    }
}