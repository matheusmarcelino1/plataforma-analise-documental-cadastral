using System.Text.RegularExpressions;

namespace AnaliseDocumental.Notificacoes.Consumer;

public static class PoliticaExecucaoConsumerAmbiente
{
    public static bool Permite(
        bool desenvolvimento,
        bool producao,
        string banco,
        string endpointSqs,
        string fila,
        bool permitirIntegracaoLocal,
        bool permitirIntegracaoE2e,
        string? provedorEmail,
        bool permitirEnvioReal,
        string? conexaoMongo,
        bool permitirAws,
        bool permitirHomologacaoAws,
        string? regiaoAws,
        string? contaAws,
        string? nomeFilaAws)
    {
        // A flag de homologacao seleciona um unico modo, sem fallback.
        if (permitirHomologacaoAws)
        {
            if (!desenvolvimento || producao || !permitirAws ||
                permitirIntegracaoLocal || permitirIntegracaoE2e ||
                permitirEnvioReal ||
                !string.Equals(provedorEmail?.Trim(), "Simulado",
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(conexaoMongo,
                    "mongodb://127.0.0.1:27017/?replicaSet=rs0",
                    StringComparison.Ordinal) ||
                !Regex.IsMatch(banco ?? string.Empty,
                    @"\Aanalise_documental_aws_sqs_[0-9a-f]{12}\z",
                    RegexOptions.CultureInvariant) ||
                !string.Equals(regiaoAws, "sa-east-1", StringComparison.Ordinal) ||
                !Regex.IsMatch(contaAws ?? string.Empty,
                    @"\A[0-9]{12}\z", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(nomeFilaAws ?? string.Empty,
                    @"\Aad-homologacao-[0-9a-f]{12}\z",
                    RegexOptions.CultureInvariant))
            {
                return false;
            }

            var endpointEsperado = $"https://sqs.{regiaoAws}.amazonaws.com";
            return string.Equals(endpointSqs, endpointEsperado,
                       StringComparison.Ordinal) &&
                   string.Equals(fila,
                       $"{endpointEsperado}/{contaAws}/{nomeFilaAws}",
                       StringComparison.Ordinal);
        }

        // Um modo local jamais pode autorizar a instanciacao do cliente AWS.
        if (permitirAws && permitirIntegracaoE2e)
            return false;

        if (!permitirAws && PoliticaExecucaoConsumerE2e.Permite(
            desenvolvimento, banco, endpointSqs, fila,
            permitirIntegracaoE2e, provedorEmail, permitirEnvioReal, conexaoMongo))
        {
            return true;
        }

        return PoliticaExecucaoConsumer.Permite(
            desenvolvimento, banco, endpointSqs, fila,
            permitirIntegracaoLocal, provedorEmail, permitirEnvioReal,
            permitirAws, producao, regiaoAws, contaAws, nomeFilaAws);
    }
}
