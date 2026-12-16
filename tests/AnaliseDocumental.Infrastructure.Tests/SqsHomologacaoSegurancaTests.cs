using System;
using AnaliseDocumental.Infrastructure.Seguranca;
using Xunit;

namespace AnaliseDocumental.Infrastructure.Tests;

public sealed class SqsHomologacaoSegurancaTests
{
    private const string Regiao = "sa-east-1";

    private const string Conta = "123456789012";

    private const string Fila =
        "ad-homologacao-abcdef123456";

    private const string Url =
        "https://sqs.sa-east-1.amazonaws.com/" +
        Conta + "/" + Fila;

    [Fact]
    public void ValidarFila_DeveAceitarDestinoAutorizado()
    {
        CredenciaisAwsHomologacao.ValidarFilaSqs(
            Regiao,
            Url,
            Conta,
            Fila);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("us-east-1")]
    [InlineData("SA-EAST-1")]
    public void ValidarFila_DeveRejeitarRegiaoInvalida(
        string? regiao)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarFilaSqs(
                regiao,
                Url,
                Conta,
                Fila));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345678901")]
    [InlineData("1234567890123")]
    [InlineData("12345678901A")]
    [InlineData("            ")]
    public void ValidarFila_DeveRejeitarContaInvalida(
        string? conta)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarFilaSqs(
                Regiao,
                Url,
                conta,
                Fila));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ad-homologacao-abcdef12345")]
    [InlineData("ad-homologacao-abcdef1234567")]
    [InlineData("ad-homologacao-ABCDEF123456")]
    [InlineData("ad-homologacao-abcdef12345g")]
    [InlineData("ad-homologacao-abcdef123456.fifo")]
    public void ValidarFila_DeveRejeitarNomeInvalido(
        string? fila)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarFilaSqs(
                Regiao,
                Url,
                Conta,
                fila));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(
        "http://sqs.sa-east-1.amazonaws.com/" +
        Conta + "/" + Fila)]
    [InlineData(
        "https://example.invalid/" +
        Conta + "/" + Fila)]
    [InlineData(
        "https://sqs.us-east-1.amazonaws.com/" +
        Conta + "/" + Fila)]
    [InlineData(
        "https://sqs.sa-east-1.amazonaws.com/" +
        "999999999999/" + Fila)]
    [InlineData(
        "https://sqs.sa-east-1.amazonaws.com/" +
        Conta + "/ad-homologacao-111111111111")]
    [InlineData(Url + "?teste=1")]
    [InlineData(Url + "#teste")]
    [InlineData(Url + "/")]
    [InlineData(
        "https://sqs.sa-east-1.amazonaws.com:443/" +
        Conta + "/" + Fila)]
    [InlineData(
        "https://usuario@sqs.sa-east-1.amazonaws.com/" +
        Conta + "/" + Fila)]
    public void ValidarFila_DeveRejeitarUrlNaoAutorizada(
        string? url)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarFilaSqs(
                Regiao,
                url,
                Conta,
                Fila));
    }
}
