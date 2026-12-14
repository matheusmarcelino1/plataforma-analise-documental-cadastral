using AnaliseDocumental.Notificacoes.Consumer;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class PoliticaExecucaoConsumerAwsTests
{
    private const string Endpoint =
        "https://sqs.sa-east-1.amazonaws.com";

    private const string Fila =
        "https://sqs.sa-east-1.amazonaws.com/123456789012/notificacoes-teste";

    private static bool Avaliar(
        bool desenvolvimento = false,
        bool producao = true,
        bool autorizacaoAws = true,
        bool autorizacaoLocal = false,
        string banco = "analise_documental",
        string? provedor = "Simulado",
        bool envioReal = false,
        string endpoint = Endpoint,
        string fila = Fila,
        string? regiao = "sa-east-1",
        string? conta = "123456789012",
        string? nomeFila = "notificacoes-teste")
    {
        return PoliticaExecucaoConsumer.Permite(
            desenvolvimento,
            banco,
            endpoint,
            fila,
            autorizacaoLocal,
            provedor,
            envioReal,
            autorizacaoAws,
            producao,
            regiao,
            conta,
            nomeFila);
    }

    [Fact]
    public void AwsProductionSimuladoAutorizado_DevePermitir()
    {
        Assert.True(Avaliar());
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void AwsSemAmbienteOuAutorizacao_DeveBloquear(
        bool producao,
        bool autorizacao,
        bool desenvolvimento)
    {
        Assert.False(Avaliar(
            producao: producao,
            autorizacaoAws: autorizacao,
            desenvolvimento: desenvolvimento));
    }

    [Theory]
    [InlineData("Ses", false)]
    [InlineData("Ses", true)]
    [InlineData("Simulado", true)]
    [InlineData(null, false)]
    public void AwsComEmailNaoSeguro_DeveBloquear(
        string? provedor,
        bool envioReal)
    {
        Assert.False(Avaliar(
            provedor: provedor,
            envioReal: envioReal));
    }

    [Theory]
    [InlineData("123456789013", "notificacoes-teste")]
    [InlineData("123456789012", "outra-fila")]
    [InlineData(null, "notificacoes-teste")]
    [InlineData("123456789012", null)]
    [InlineData("abc", "notificacoes-teste")]
    public void AwsComIdentificacaoIncorreta_DeveBloquear(
        string? conta,
        string? nomeFila)
    {
        Assert.False(Avaliar(
            conta: conta,
            nomeFila: nomeFila));
    }

    [Theory]
    [InlineData(
        "http://sqs.sa-east-1.amazonaws.com",
        "https://sqs.sa-east-1.amazonaws.com/123456789012/notificacoes-teste")]
    [InlineData(
        "https://sqs.us-east-1.amazonaws.com",
        "https://sqs.us-east-1.amazonaws.com/123456789012/notificacoes-teste")]
    [InlineData(
        "https://sqs.sa-east-1.amazonaws.com",
        "https://sqs.sa-east-1.amazonaws.com/123456789012/notificacoes-teste?x=1")]
    [InlineData(
        "https://sqs.sa-east-1.amazonaws.com",
        "https://outro.exemplo.com/123456789012/notificacoes-teste")]
    public void AwsComEndpointOuUrlIncorreta_DeveBloquear(
        string endpoint,
        string fila)
    {
        Assert.False(Avaliar(
            endpoint: endpoint,
            fila: fila));
    }

    [Fact]
    public void AwsComRegiaoIncorreta_DeveBloquear()
    {
        Assert.False(Avaliar(regiao: "us-east-1"));
    }

    [Fact]
    public void AwsComBancoIncorreto_DeveBloquear()
    {
        Assert.False(Avaliar(
            banco: "analise_documental_consumo_teste"));
    }

    [Fact]
    public void AwsComIntegracaoLocalSimultanea_DeveBloquear()
    {
        Assert.False(Avaliar(autorizacaoLocal: true));
    }

    [Fact]
    public void AwsNaoDeveLiberarModoLocalImplicitamente()
    {
        Assert.False(PoliticaExecucaoConsumer.Permite(
            true,
            "analise_documental",
            "http://127.0.0.1:9324",
            "http://127.0.0.1:9324/000000000000/analise-documental-notificacoes",
            true,
            "Simulado",
            false,
            true,
            false,
            "sa-east-1",
            "123456789012",
            "notificacoes-teste"));
    }
}