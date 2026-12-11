using AnaliseDocumental.Domain.Exceptions;
using AnaliseDocumental.Domain.ValueObjects;

namespace AnaliseDocumental.Domain.Tests.ValueObjects;

public class ArquivoDocumentoTests
{
    [Fact]
    public void DeveCriarArquivoPdfValido()
    {
        var arquivo = new ArquivoDocumento(
            "documento.pdf",
            "documentos/123/documento.pdf",
            "application/pdf");

        Assert.Equal("documento.pdf", arquivo.NomeOriginal);
        Assert.Equal(
            "documentos/123/documento.pdf",
            arquivo.ChaveStorage);
        Assert.Equal(
            "application/pdf",
            arquivo.ContentType);
    }

    [Fact]
    public void DeveCriarArquivoImagemValido()
    {
        var arquivo = new ArquivoDocumento(
            "cnh.jpg",
            "documentos/123/cnh.jpg",
            "image/jpeg");

        Assert.Equal("image/jpeg", arquivo.ContentType);
    }

    [Fact]
    public void DeveLancarExcecaoQuandoContentTypeNaoForPermitido()
    {
        Assert.Throws<DomainException>(() =>
            new ArquivoDocumento(
                "arquivo.exe",
                "documentos/123/arquivo.exe",
                "application/x-msdownload"));
    }

    [Fact]
    public void DeveLancarExcecaoQuandoNomeForVazio()
    {
        Assert.Throws<DomainException>(() =>
            new ArquivoDocumento(
                "",
                "documentos/123/documento.pdf",
                "application/pdf"));
    }
}