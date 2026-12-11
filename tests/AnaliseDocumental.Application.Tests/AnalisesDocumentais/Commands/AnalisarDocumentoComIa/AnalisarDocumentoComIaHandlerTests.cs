using AnaliseDocumental.Application.Abstractions.Ia;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.AnalisarDocumentoComIa;
using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.ValueObjects;
using Moq;

using AnaliseDocumentalEntity =
    AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Application.Tests
    .AnalisesDocumentais
    .Commands
    .AnalisarDocumentoComIa;

public sealed class AnalisarDocumentoComIaHandlerTests
{
    // CPFs de exemplo usados exclusivamente em testes automatizados.
    private const string CpfCadastrado = "52998224725";
    private const string OutroCpfValido = "11144477735";

    [Fact]
    public async Task DeveConcluirAnaliseComNomeECpfCompativeis()
    {
        var (analise, repositoryMock, iaServiceMock, conclusaoMock) =
            await ExecutarAnaliseAsync(
                """
                CARTEIRA NACIONAL DE HABILITACAO
                JOAO DA SILVA
                CPF 52998224725
                """,
                nomeEncontrado: "João da Silva");

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Equal(StatusProcessamento.Concluido, analise.Status);
        Assert.Equal("CNH", resultado.TipoDocumento);
        Assert.Equal(true, resultado.NomeCompativel);
        Assert.Equal(true, resultado.CpfCompativel);
        Assert.Empty(resultado.InformacoesAusentes);
        Assert.Empty(resultado.Inconsistencias);
        Assert.NotNull(analise.DataAnaliseIa);

        conclusaoMock.Verify(
            x => x.SalvarConclusaoAsync(
                analise,
                It.IsAny<CancellationToken>()),
            Times.Once);

        iaServiceMock.Verify(
            x => x.AnalisarAsync(
                analise.TextoExtraido!,
                analise.NomeCompleto,
                analise.Cpf.Valor,
                It.IsAny<CancellationToken>(),
                It.IsAny<double?>()),
            Times.Once);
    }

    [Fact]
    public async Task DeveReconhecerCpfFormatadoNoTextoOcr()
    {
        var (analise, _, _, _) = await ExecutarAnaliseAsync(
            """
            CARTEIRA NACIONAL DE HABILITACAO
            JOAO DA SILVA
            CPF: 529.982.247-25
            """);

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Equal(true, resultado.CpfCompativel);
        Assert.DoesNotContain("CPF", resultado.InformacoesAusentes);
    }

    [Fact]
    public async Task DeveMarcarCpfComoIncompativelQuandoDiferente()
    {
        var (analise, _, _, _) = await ExecutarAnaliseAsync(
            $"""
            CARTEIRA NACIONAL DE HABILITACAO
            JOAO DA SILVA
            CPF {OutroCpfValido}
            """);

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Equal(false, resultado.CpfCompativel);
        Assert.DoesNotContain("CPF", resultado.InformacoesAusentes);
        Assert.Contains(
            "O CPF encontrado no documento diverge do CPF informado.",
            resultado.Inconsistencias);
    }

    [Fact]
    public async Task DeveMarcarCpfComoIndeterminadoQuandoNaoEncontrado()
    {
        var (analise, _, _, _) = await ExecutarAnaliseAsync(
            """
            CARTEIRA NACIONAL DE HABILITACAO
            JOAO DA SILVA
            CPF ILEGIVEL
            """);

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Null(resultado.CpfCompativel);
        Assert.Contains("CPF", resultado.InformacoesAusentes);
        Assert.DoesNotContain(
            "O CPF encontrado no documento diverge do CPF informado.",
            resultado.Inconsistencias);
    }

    [Fact]
    public async Task DeveIgnorarCpfComDigitosVerificadoresInvalidos()
    {
        var (analise, _, _, _) = await ExecutarAnaliseAsync(
            """
            CARTEIRA NACIONAL DE HABILITACAO
            JOAO DA SILVA
            CPF 111.111.111-11
            """);

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Null(resultado.CpfCompativel);
        Assert.Contains("CPF", resultado.InformacoesAusentes);
    }

    [Fact]
    public async Task DeveMarcarNomeComoIncompativelQuandoDiferente()
    {
        var (analise, _, _, _) = await ExecutarAnaliseAsync(
            """
            CARTEIRA NACIONAL DE HABILITACAO
            JOAO DA SILVA
            CPF 52998224725
            """,
            nomeEncontrado: "Maria dos Santos");

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Equal(false, resultado.NomeCompativel);
        Assert.Equal(true, resultado.CpfCompativel);
        Assert.Contains(
            "O nome encontrado no documento diverge do nome informado.",
            resultado.Inconsistencias);
    }

    [Fact]
    public async Task DeveMarcarNomeComoIndeterminadoQuandoNaoEncontrado()
    {
        var (analise, _, _, _) = await ExecutarAnaliseAsync(
            """
            CARTEIRA NACIONAL DE HABILITACAO
            TEXTO DO DOCUMENTO
            CPF 52998224725
            """,
            nomeEncontrado: null);

        var resultado = Assert.IsType<ResultadoAnalise>(
            analise.ResultadoAnalise);

        Assert.Null(resultado.NomeCompativel);
        Assert.Contains("Nome", resultado.InformacoesAusentes);
        Assert.DoesNotContain(
            "O nome encontrado no documento diverge do nome informado.",
            resultado.Inconsistencias);
    }

    [Fact]
    public async Task NaoDeveChamarIaQuandoAnaliseJaEstiverConcluida()
    {
        var repositoryMock =
            new Mock<IAnaliseDocumentalRepository>();

        var iaServiceMock =
            new Mock<IAnaliseIaService>();

        var conclusaoMock =
            new Mock<IConclusaoComOutboxRepository>();

        var analise = CriarAnaliseProcessandoComOcr(
            """
            CARTEIRA NACIONAL DE HABILITACAO
            JOAO DA SILVA
            CPF 52998224725
            """);

        analise.ConcluirAnalise(
            new ResultadoAnalise(
                "CNH",
                true,
                true,
                "Documento compativel.",
                "Sem inconsistencias."));

        repositoryMock
            .Setup(x => x.BuscarPorIdAsync(
                analise.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(analise);

        var handler = new AnalisarDocumentoComIaHandler(
            repositoryMock.Object,
            iaServiceMock.Object,
            conclusaoMock.Object);

        await handler.HandleAsync(
            new AnalisarDocumentoComIaCommand(analise.Id));

        iaServiceMock.Verify(
            x => x.AnalisarAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<double?>()),
            Times.Never);

        conclusaoMock.Verify(
            x => x.SalvarConclusaoAsync(
                It.IsAny<AnaliseDocumentalEntity>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static async Task<(
        AnaliseDocumentalEntity Analise,
        Mock<IAnaliseDocumentalRepository> RepositoryMock,
        Mock<IAnaliseIaService> IaServiceMock,
        Mock<IConclusaoComOutboxRepository> ConclusaoMock)> ExecutarAnaliseAsync(
        string textoOcr,
        string? nomeEncontrado = "Joao da Silva")
    {
        var analise = CriarAnaliseProcessandoComOcr(textoOcr);

        var repositoryMock =
            new Mock<IAnaliseDocumentalRepository>();

        var iaServiceMock =
            new Mock<IAnaliseIaService>();

        var conclusaoMock =
            new Mock<IConclusaoComOutboxRepository>();

        repositoryMock
            .Setup(x => x.BuscarPorIdAsync(
                analise.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(analise);

        iaServiceMock
            .Setup(x => x.AnalisarAsync(
                analise.TextoExtraido!,
                analise.NomeCompleto,
                analise.Cpf.Valor,
                It.IsAny<CancellationToken>(),
                It.IsAny<double?>()))
            .ReturnsAsync(
                new ResultadoAnaliseIa(
                    TipoDocumento: "CNH",
                    NomeCompativel: null,
                    CpfCompativel: null,
                    Resumo: "Documento analisado.",
                    Observacoes: "Verificacao automatizada.",
                    QualidadeDocumento: NivelQualidadeDocumento.Alta,
                    DocumentoLegivel: true,
                    NomeEncontrado: nomeEncontrado));

        var handler = new AnalisarDocumentoComIaHandler(
            repositoryMock.Object,
            iaServiceMock.Object,
            conclusaoMock.Object);

        await handler.HandleAsync(
            new AnalisarDocumentoComIaCommand(analise.Id));

        return (analise, repositoryMock, iaServiceMock, conclusaoMock);
    }

    private static AnaliseDocumentalEntity CriarAnaliseProcessandoComOcr(
        string textoOcr)
    {
        var analise = new AnaliseDocumentalEntity(
            "Joao da Silva",
            new Cpf(CpfCadastrado),
            new Email("teste@example.com"),
            new ArquivoDocumento(
                "documento.pdf",
                "documentos/teste/documento.pdf",
                "application/pdf"));

        analise.IniciarProcessamento();

        analise.RegistrarResultadoOcr(
            textoOcr,
            confiancaOcr: 95.5);

        return analise;
    }
}
