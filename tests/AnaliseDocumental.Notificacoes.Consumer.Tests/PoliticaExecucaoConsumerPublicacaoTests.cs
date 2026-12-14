using AnaliseDocumental.Notificacoes.Consumer;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class PoliticaExecucaoConsumerPublicacaoTests
{
    private const string EndpointLocal =
        "http://127.0.0.1:9324";

    private const string BancoTeste =
        "analise_documental_consumo_teste";

    private const string BancoPrincipal =
        "analise_documental";

    private const string FilaTeste =
        "http://127.0.0.1:9324/000000000000/analise-documental-notificacoes-consumo-teste";

    private const string FilaPrincipal =
        "http://127.0.0.1:9324/000000000000/analise-documental-notificacoes";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModoTesteLocalSimulado_DeveSerPermitido(
        bool desenvolvimento)
    {
        var permite = PoliticaExecucaoConsumer.Permite(
            desenvolvimento,
            BancoTeste,
            EndpointLocal,
            FilaTeste,
            false,
            "Simulado",
            false);

        Assert.True(permite);
    }

    [Fact]
    public void IntegracaoLocalExplicita_DeveSerPermitida()
    {
        var permite = PoliticaExecucaoConsumer.Permite(
            true,
            BancoPrincipal,
            EndpointLocal,
            FilaPrincipal,
            true,
            "Simulado",
            false);

        Assert.True(permite);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void IntegracaoPrincipalSemRequisitos_DeveSerBloqueada(
        bool desenvolvimento,
        bool permitirIntegracaoLocal)
    {
        var permite = PoliticaExecucaoConsumer.Permite(
            desenvolvimento,
            BancoPrincipal,
            EndpointLocal,
            FilaPrincipal,
            permitirIntegracaoLocal,
            "Simulado",
            false);

        Assert.False(permite);
    }

    [Theory]
    [InlineData(
        "https://sqs.sa-east-1.amazonaws.com",
        "https://sqs.sa-east-1.amazonaws.com/123456789012/notificacoes")]
    [InlineData(
        "http://127.0.0.1:9325",
        "http://127.0.0.1:9325/000000000000/analise-documental-notificacoes-consumo-teste")]
    public void EndpointNaoAutorizado_DeveSerBloqueado(
        string endpoint,
        string fila)
    {
        var teste = PoliticaExecucaoConsumer.Permite(
            false,
            BancoTeste,
            endpoint,
            fila,
            false,
            "Simulado",
            false);

        var integracao = PoliticaExecucaoConsumer.Permite(
            true,
            BancoPrincipal,
            endpoint,
            fila,
            true,
            "Simulado",
            false);

        Assert.False(teste);
        Assert.False(integracao);
    }

    [Theory]
    [InlineData("Ses", true)]
    [InlineData("Ses", false)]
    [InlineData("Simulado", true)]
    [InlineData(null, true)]
    public void EnvioRealOuProvedorNaoPermitido_DeveSerBloqueado(
        string? provedor,
        bool permitirEnvioReal)
    {
        var teste = PoliticaExecucaoConsumer.Permite(
            false,
            BancoTeste,
            EndpointLocal,
            FilaTeste,
            false,
            provedor,
            permitirEnvioReal);

        var integracao = PoliticaExecucaoConsumer.Permite(
            true,
            BancoPrincipal,
            EndpointLocal,
            FilaPrincipal,
            true,
            provedor,
            permitirEnvioReal);

        Assert.False(teste);
        Assert.False(integracao);
    }

    [Theory]
    [InlineData(
        "http://127.0.0.1:9324/000000000000/analise-documental-notificacoes-consumo-teste?teste=1")]
    [InlineData(
        "http://user@127.0.0.1:9324/000000000000/analise-documental-notificacoes-consumo-teste")]
    [InlineData(
        "http://127.0.0.1:9324/000000000000/analise-documental-notificacoes")]
    [InlineData(
        "https://127.0.0.1:9324/000000000000/analise-documental-notificacoes-consumo-teste")]
    public void FilaLocalInvalida_DeveSerBloqueada(
        string fila)
    {
        var permite = PoliticaExecucaoConsumer.Permite(
            false,
            BancoTeste,
            EndpointLocal,
            fila,
            false,
            "Simulado",
            false);

        Assert.False(permite);
    }

    [Fact]
    public void IntegracaoPrincipalNaoAceitaProvedorOmitido()
    {
        var permite = PoliticaExecucaoConsumer.Permite(
            true,
            BancoPrincipal,
            EndpointLocal,
            FilaPrincipal,
            true,
            null,
            false);

        Assert.False(permite);
    }
}