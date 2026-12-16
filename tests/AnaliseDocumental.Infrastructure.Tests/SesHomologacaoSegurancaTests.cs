using System;
using AnaliseDocumental.Infrastructure.Seguranca;
using Xunit;

namespace AnaliseDocumental.Infrastructure.Tests;

public sealed class SesHomologacaoSegurancaTests
{
    private const string Regiao = "sa-east-1";

    private const string Email =
        "homologacao@example.invalid";

    [Fact]
    public void DeveAceitarEnderecoAutorizado()
    {
        CredenciaisAwsHomologacao.ValidarRemetenteSes(
            Regiao,
            Email,
            Email);

        CredenciaisAwsHomologacao.ValidarDestinatarioSes(
            Email,
            Email);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("outro@example.invalid")]
    [InlineData("Homologacao@example.invalid")]
    [InlineData("homologacao@example.invalid ")]
    [InlineData("Nome <homologacao@example.invalid>")]
    [InlineData("homologacao@example.invalid\r\n")]
    [InlineData("homologacao@example.invalid,outro@example.invalid")]
    public void DeveRejeitarEnderecoNaoAutorizado(
        string? endereco)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarRemetenteSes(
                Regiao,
                endereco,
                Email));

        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarDestinatarioSes(
                endereco,
                Email));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalido")]
    [InlineData("Nome <homologacao@example.invalid>")]
    [InlineData(" homologacao@example.invalid")]
    [InlineData("homologacao@example.invalid\r\n")]
    [InlineData("a@example.invalid,b@example.invalid")]
    [InlineData("a@@example.invalid")]
    public void DeveRejeitarConfiguracaoInvalida(
        string? endereco)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarRemetenteSes(
                Regiao,
                endereco,
                endereco));

        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarDestinatarioSes(
                endereco,
                endereco));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("us-east-1")]
    [InlineData("SA-EAST-1")]
    public void DeveRejeitarRegiaoNaoAutorizada(
        string? regiao)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarRemetenteSes(
                regiao,
                Email,
                Email));
    }
}
