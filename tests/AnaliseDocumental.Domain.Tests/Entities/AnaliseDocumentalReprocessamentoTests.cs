using AnaliseDocumentalEntity = global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;
using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.Exceptions;
using AnaliseDocumental.Domain.ValueObjects;
using Xunit;

namespace AnaliseDocumental.Domain.Tests.Entities;

public sealed class AnaliseDocumentalReprocessamentoTests
{
    [Fact]
    public void DeveRegistrarErroAposInicioDoProcessamento()
    {
        var analise = CriarAnalise();
        analise.IniciarProcessamento();

        analise.RegistrarFalhaProcessamento();

        Assert.Equal(
            StatusProcessamento.ErroProcessamento,
            analise.Status);

        Assert.NotNull(analise.DataAtualizacao);
    }

    [Fact]
    public void DevePermitirRetomadaDeAnaliseEmErro()
    {
        var analise = CriarAnalise();
        analise.IniciarProcessamento();
        analise.RegistrarFalhaProcessamento();

        analise.IniciarProcessamento();

        Assert.Equal(
            StatusProcessamento.Processando,
            analise.Status);
    }

    [Fact]
    public void DevePreservarOcrAposFalha()
    {
        var analise = CriarAnalise();
        analise.IniciarProcessamento();
        analise.RegistrarResultadoOcr(
            "FICHA CADASTRAL DE TESTE. CPF 123.456.789-09.",
            98.5);

        analise.RegistrarFalhaProcessamento();
        analise.IniciarProcessamento();

        Assert.Equal(
            StatusProcessamento.Processando,
            analise.Status);
        Assert.NotNull(analise.TextoExtraido);
        Assert.Equal(98.5, analise.ConfiancaOcr);
    }

    [Fact]
    public void NaoDeveRegistrarErroSemIniciarProcessamento()
    {
        var analise = CriarAnalise();

        Action executar = () =>
            analise.RegistrarFalhaProcessamento();

        Assert.Throws<DomainException>(executar);

        Assert.Equal(
            StatusProcessamento.PendenteProcessamento,
            analise.Status);
    }

    [Fact]
    public void DeveIgnorarMarcacaoDeErroRepetida()
    {
        var analise = CriarAnalise();
        analise.IniciarProcessamento();
        analise.RegistrarFalhaProcessamento();

        var dataOriginal = analise.DataAtualizacao;

        analise.RegistrarFalhaProcessamento();

        Assert.Equal(
            StatusProcessamento.ErroProcessamento,
            analise.Status);
        Assert.Equal(dataOriginal, analise.DataAtualizacao);
    }

    private static AnaliseDocumentalEntity CriarAnalise()
    {
        return new AnaliseDocumentalEntity(
            "Pessoa Teste",
            new Cpf("12345678909"),
            new Email("teste@example.com"),
            new ArquivoDocumento(
                "documento.pdf",
                "documentos/testes/documento.pdf",
                "application/pdf"));
    }
}
