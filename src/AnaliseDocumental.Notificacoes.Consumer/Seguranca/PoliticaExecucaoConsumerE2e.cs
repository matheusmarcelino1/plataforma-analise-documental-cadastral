using System;
using System.Text.RegularExpressions;

namespace AnaliseDocumental.Notificacoes.Consumer;

public static class PoliticaExecucaoConsumerE2e
{
    private static readonly Regex BancoE2e = new(
        @"^analise_documental_e2e_([0-9a-f]{12})$",
        RegexOptions.CultureInvariant);

    public static bool Permite(
        bool desenvolvimento,
        string banco,
        string endpointSqs,
        string fila,
        bool permitirIntegracaoE2e,
        string? provedorEmail,
        bool permitirEnvioReal,
        string? conexaoMongo)
    {
        if (!string.Equals(
            conexaoMongo,
            "mongodb://127.0.0.1:27017/?replicaSet=rs0",
            StringComparison.Ordinal))
        {
            return false;
        }

        if (!desenvolvimento ||
            !permitirIntegracaoE2e ||
            permitirEnvioReal ||
            !string.Equals(
                provedorEmail?.Trim(),
                "Simulado",
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(
            endpointSqs,
            "http://127.0.0.1:9324",
            StringComparison.Ordinal))
        {
            return false;
        }

        var bancoMatch = BancoE2e.Match(banco ?? string.Empty);

        if (!bancoMatch.Success)
        {
            return false;
        }

        if (!Uri.TryCreate(
            fila,
            UriKind.Absolute,
            out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp ||
            (uri.Host != "localhost" &&
             uri.Host != "127.0.0.1") ||
            uri.Port != 9324 ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        var id = bancoMatch.Groups[1].Value;

        var prefixoPadrao =
            "/000000000000/ad-e2e-notificacoes-" +
            id + "-";
        var prefixoRegras =
            "/000000000000/ad-e2e-regras-notificacoes-" +
            id + "-";

        var prefixoValido =
            uri.AbsolutePath.StartsWith(prefixoPadrao, StringComparison.Ordinal)
                ? prefixoPadrao
                : uri.AbsolutePath.StartsWith(prefixoRegras, StringComparison.Ordinal)
                    ? prefixoRegras
                    : null;

        if (prefixoValido is null)
        {
            return false;
        }

        var sufixo = uri.AbsolutePath[prefixoValido.Length..];

        return Regex.IsMatch(
            sufixo,
            @"^[0-9a-f]{8}$",
            RegexOptions.CultureInvariant);
    }
}