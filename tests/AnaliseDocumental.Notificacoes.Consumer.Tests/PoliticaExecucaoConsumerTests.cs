using AnaliseDocumental.Notificacoes.Consumer;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class PoliticaExecucaoConsumerTests
{
    private const string Endpoint =
        "http://127.0.0.1:9324";

    private const string FilaPrincipal =
        "http://127.0.0.1:9324/000000000000/analise-documental-notificacoes";

    private const string FilaTeste =
        "http://localhost:9324/000000000000/analise-documental-notificacoes-consumo-teste";

    private static bool Integracao(
        bool desenvolvimento = true,
        bool autorizacao = true,
        string banco = "analise_documental",
        string endpoint = Endpoint,
        string fila = FilaPrincipal,
        string? provedor = "Simulado",
        bool envioReal = false)
    {
        return PoliticaExecucaoConsumer.Permite(
            desenvolvimento,
            banco,
            endpoint,
            fila,
            autorizacao,
            provedor,
            envioReal);
    }

    [Fact]
    public void ModoTesteOriginal_DeveSerPermitido()
    {
        var resultado = PoliticaExecucaoConsumer.Permite(
            false,
            "analise_documental_consumo_teste",
            Endpoint,
            FilaTeste,
            false,
            null,
            false);

        Assert.True(resultado);
    }

    [Fact]
    public void IntegracaoLocalAutorizada_DeveSerPermitida()
    {
        Assert.True(Integracao());
    }

    [Theory]
    [InlineData(false, true, "Simulado", false)]
    [InlineData(true, false, "Simulado", false)]
    [InlineData(true, true, "SES", false)]
    [InlineData(true, true, "Simulado", true)]
    [InlineData(true, true, null, false)]
    public void IntegracaoSemRequisitos_DeveSerBloqueada(
        bool desenvolvimento,
        bool autorizacao,
        string? provedor,
        bool envioReal)
    {
        Assert.False(Integracao(
            desenvolvimento: desenvolvimento,
            autorizacao: autorizacao,
            provedor: provedor,
            envioReal: envioReal));
    }

    [Theory]
    [InlineData("outro_banco")]
    [InlineData("analise_documental_consumo_teste")]
    public void IntegracaoComBancoIncorreto_DeveSerBloqueada(
        string banco)
    {
        Assert.False(Integracao(banco: banco));
    }

    [Theory]
    [InlineData("https://sqs.us-east-1.amazonaws.com")]
    [InlineData("http://localhost:9325")]
    [InlineData("http://127.0.0.1:9324/")]
    public void IntegracaoComEndpointIncorreto_DeveSerBloqueada(
        string endpoint)
    {
        Assert.False(Integracao(endpoint: endpoint));
    }

    [Theory]
    [InlineData("https://example.com/analise-documental-notificacoes")]
    [InlineData("http://localhost:9324/000000000000/analise-documental-notificacoes-consumo-teste")]
    [InlineData("http://127.0.0.1:9324/999999999999/analise-documental-notificacoes")]
    [InlineData("http://127.0.0.1:9324/000000000000/analise-documental-notificacoes?extra=1")]
    public void IntegracaoComFilaIncorreta_DeveSerBloqueada(
        string fila)
    {
        Assert.False(Integracao(fila: fila));
    }

    [Theory]
    [InlineData("SES", false)]
    [InlineData("SES", true)]
    [InlineData("Simulado", true)]
    public void ModoTeste_ComProvedorNaoSimulado_DeveSerBloqueado(
        string provedor,
        bool envioReal)
    {
        var resultado = PoliticaExecucaoConsumer.Permite(
            false,
            "analise_documental_consumo_teste",
            Endpoint,
            FilaTeste,
            false,
            provedor,
            envioReal);

        Assert.False(resultado);
    }
    [Fact]
    public void ModoTesteComFilaExterna_DeveSerBloqueado()
    {
        var resultado = PoliticaExecucaoConsumer.Permite(
            false,
            "analise_documental_consumo_teste",
            Endpoint,
            "https://example.com/analise-documental-notificacoes-consumo-teste",
            false,
            "Simulado",
            false);

        Assert.False(resultado);
    }
}