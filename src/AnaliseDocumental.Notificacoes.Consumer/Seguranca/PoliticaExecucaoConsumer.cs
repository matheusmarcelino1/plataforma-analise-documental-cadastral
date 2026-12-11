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
        bool permitirEnvioReal)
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

        return modoTeste || modoIntegracao;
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