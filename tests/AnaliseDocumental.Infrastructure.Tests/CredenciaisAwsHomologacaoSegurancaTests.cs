using System;
using Amazon.Runtime;
using AnaliseDocumental.Infrastructure.Seguranca;
using Xunit;

namespace AnaliseDocumental.Infrastructure.Tests;

public sealed class CredenciaisAwsHomologacaoSegurancaTests
{
    private const string Conta = "123456789012";

    private const string Arn =
        "arn:aws:iam::123456789012:user/analise-documental-dev";

    [Fact]
    public void ContaValida_DeveSerAceita()
    {
        Assert.Equal(
            Conta,
            CredenciaisAwsHomologacao.ValidarContaEsperada(
                Conta));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345678901")]
    [InlineData("1234567890123")]
    [InlineData("12345678901A")]
    [InlineData("            ")]
    [InlineData("12345678901\u0662")]
    public void ContaInvalida_DeveSerRejeitada(
        string? conta)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao
                .ValidarContaEsperada(conta));
    }

    [Fact]
    public void RegiaoAutorizada_DeveSerAceita()
    {
        CredenciaisAwsHomologacao.ValidarRegiao(
            "sa-east-1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("us-east-1")]
    [InlineData("SA-EAST-1")]
    public void RegiaoNaoAutorizada_DeveSerRejeitada(
        string? regiao)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao
                .ValidarRegiao(regiao));
    }

    [Fact]
    public void IdentidadeEsperada_DeveSerAceita()
    {
        CredenciaisAwsHomologacao.ValidarIdentidade(
            Conta,
            Conta,
            Arn);
    }

    [Theory]
    [InlineData(null, Arn)]
    [InlineData(Conta, null)]
    [InlineData("999999999999", Arn)]
    [InlineData(
        Conta,
        "arn:aws:iam::999999999999:user/analise-documental-dev")]
    [InlineData(
        Conta,
        "arn:aws:iam::123456789012:root")]
    [InlineData(
        Conta,
        "arn:aws:sts::123456789012:assumed-role/role/session")]
    [InlineData(
        Conta,
        "arn:aws:iam::123456789012:user/outro-usuario")]
    [InlineData(
        Conta,
        "arn:aws:iam::123456789012:user/Analise-Documental-Dev")]
    public void IdentidadeNaoAutorizada_DeveSerRejeitada(
        string? contaRetornada,
        string? arnRetornado)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarIdentidade(
                Conta,
                contaRetornada,
                arnRetornado));
    }

    [Fact]
    public void CredencialAusente_DeveSerRejeitada()
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao
                .ValidarTipoCredencial(null));
    }

    [Fact]
    public void CredencialPermanente_DeveSerRejeitada()
    {
        var credentials = new BasicAWSCredentials(
            "ficticio",
            "ficticio");

        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao
                .ValidarTipoCredencial(credentials));
    }

    [Fact]
    public void CredencialSessionComum_DeveSerRejeitada()
    {
        var credentials = new SessionAWSCredentials(
            "ficticio",
            "ficticio",
            "ficticio");

        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao
                .ValidarTipoCredencial(credentials));
    }
}
