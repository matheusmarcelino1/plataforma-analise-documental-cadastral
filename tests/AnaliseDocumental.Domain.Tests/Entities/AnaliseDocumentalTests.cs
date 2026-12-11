using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.Exceptions;
using AnaliseDocumental.Domain.Tests.Builders;
using AnaliseDocumental.Domain.ValueObjects;


namespace AnaliseDocumental.Domain.Tests.Entities;

public class AnaliseDocumentalTests
{
    [Fact]
    public void DeveCriarAnaliseComoPendenteDeProcessamento()
    {
        // Arrange / Act
        var analise = new AnaliseDocumentalBuilder()
            .Build();

        // Assert
        Assert.NotEqual(Guid.Empty, analise.Id);

        Assert.Equal(
            StatusProcessamento.PendenteProcessamento,
            analise.Status);
    }

    [Fact]
    public void DeveConcluirAnaliseQuandoEstiverProcessandoComOcrRegistrado()
    {
        var analise = new AnaliseDocumentalBuilder().Build();

        analise.IniciarProcessamento();

        analise.RegistrarResultadoOcr(
            "texto extraído",
            95.5);

        var resultado = new ResultadoAnalise(
            "CNH",
            true,
            true,
            "Documento compatível com os dados informados.",
            "Sem inconsistências relevantes.");

        analise.ConcluirAnalise(resultado);

        Assert.Equal(
            StatusProcessamento.Concluido,
            analise.Status);

        Assert.NotNull(
            analise.ResultadoAnalise);

        Assert.Equal(
            "CNH",
            analise.ResultadoAnalise.TipoDocumento);

        Assert.True(
            analise.ResultadoAnalise.NomeCompativel);

        Assert.True(
            analise.ResultadoAnalise.CpfCompativel);

        Assert.NotNull(
            analise.DataAnaliseIa);

        Assert.NotNull(
            analise.DataAtualizacao);
    }

    [Fact]
    public void NaoDeveConcluirAnaliseSemResultadoOcr()
    {
        var analise = new AnaliseDocumentalBuilder().Build();

        analise.IniciarProcessamento();

        var resultado = new ResultadoAnalise(
            "CNH",
            true,
            true,
            "Documento analisado.",
            string.Empty);

        var exception = Assert.Throws<DomainException>(
            () => analise.ConcluirAnalise(
                resultado));

        Assert.Equal(
            "A análise não pode ser concluída sem resultado de OCR.",
            exception.Message);

        Assert.Equal(
            StatusProcessamento.Processando,
            analise.Status);
    }

    [Fact]
    public void DeveIniciarProcessamentoQuandoEstiverPendente()
    {
        // Arrange
        var analise = new AnaliseDocumentalBuilder()
            .Build();

        // Act
        analise.IniciarProcessamento();

        // Assert
        Assert.Equal(
            StatusProcessamento.Processando,
            analise.Status);
    }

    [Fact]
    public void DeveManterProcessamentoQuandoJaEstiverProcessando()
    {
        // Arrange
        var analise = new AnaliseDocumentalBuilder()
            .Build();

        analise.IniciarProcessamento();

        var dataAtualizacaoInicial =
            analise.DataAtualizacao;

        // Act
        var exception =
            Record.Exception(
                () => analise.IniciarProcessamento());

        // Assert
        Assert.Null(exception);

        Assert.Equal(
            StatusProcessamento.Processando,
            analise.Status);

        Assert.Equal(
            dataAtualizacaoInicial,
            analise.DataAtualizacao);
    }

    [Fact]
    public void DeveLancarExcecaoQuandoNomeForVazio()
    {
        // Act
        Action act = () =>
        {
            _ = new AnaliseDocumentalBuilder()
                .ComNome("")
                .Build();
        };

        // Assert
        Assert.Throws<DomainException>(act);
    }
}