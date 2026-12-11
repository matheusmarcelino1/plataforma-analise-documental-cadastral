using AnaliseDocumental.Application.Abstractions.Messaging;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Abstractions.Storage;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.CadastrarAnaliseDocumental;
using AnaliseDocumental.Application.AnalisesDocumentais.Events;
using Moq;

using AnaliseDocumentalEntity =
    global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;

using DomainException =
    global::AnaliseDocumental.Domain.Exceptions.DomainException;

namespace AnaliseDocumental.Application.Tests
    .AnalisesDocumentais
    .Commands
    .CadastrarAnaliseDocumental;

public class CadastrarAnaliseDocumentalHandlerTests
{
    private const string DocumentoRecebidoTopic =
        "documentos-cadastrais.recebidos.v1";

    [Fact]
    public async Task DeveCadastrarAnaliseDocumentalComSucesso()
    {
        // Arrange
        var arquivoStorageMock =
            new Mock<IArquivoStorage>();

        var repositoryMock =
            new Mock<IAnaliseDocumentalRepository>();

        var eventoPublisherMock =
            new Mock<IEventoPublisher>();

        arquivoStorageMock
            .Setup(x => x.SalvarAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                "documentos/123/documento.pdf");

        var handler =
            new CadastrarAnaliseDocumentalHandler(
                arquivoStorageMock.Object,
                repositoryMock.Object,
                eventoPublisherMock.Object,
                DocumentoRecebidoTopic);

        using var stream =
            new MemoryStream();

        var command =
            new CadastrarAnaliseDocumentalCommand(
                "Matheus Marcelino",
                "52998224725",
                "matheus@email.com",
                stream,
                "documento.pdf",
                "application/pdf");

        // Act
        var id =
            await handler.HandleAsync(command);

        // Assert
        Assert.NotEqual(
            Guid.Empty,
            id);

        arquivoStorageMock.Verify(
            x => x.SalvarAsync(
                stream,
                "documento.pdf",
                "application/pdf",
                It.IsAny<CancellationToken>()),
            Times.Once);

        repositoryMock.Verify(
            x => x.AdicionarAsync(
                It.IsAny<AnaliseDocumentalEntity>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        eventoPublisherMock.Verify(
            x => x.PublicarAsync(
                DocumentoRecebidoTopic,
                It.IsAny<string>(),
                It.IsAny<DocumentoRecebidoEvent>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task NaoDeveCadastrarQuandoCpfForInvalido()
    {
        // Arrange
        var arquivoStorageMock =
            new Mock<IArquivoStorage>();

        var repositoryMock =
            new Mock<IAnaliseDocumentalRepository>();

        var eventoPublisherMock =
            new Mock<IEventoPublisher>();

        var handler =
            new CadastrarAnaliseDocumentalHandler(
                arquivoStorageMock.Object,
                repositoryMock.Object,
                eventoPublisherMock.Object,
                DocumentoRecebidoTopic);

        using var stream =
            new MemoryStream();

        var command =
            new CadastrarAnaliseDocumentalCommand(
                "Matheus Marcelino",
                "11111111111",
                "matheus@email.com",
                stream,
                "documento.pdf",
                "application/pdf");

        // Act
        Func<Task> act =
            () => handler.HandleAsync(command);

        // Assert
        await Assert.ThrowsAsync<DomainException>(
            act);

        arquivoStorageMock.Verify(
            x => x.SalvarAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        repositoryMock.Verify(
            x => x.AdicionarAsync(
                It.IsAny<AnaliseDocumentalEntity>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        eventoPublisherMock.Verify(
            x => x.PublicarAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<DocumentoRecebidoEvent>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }
}