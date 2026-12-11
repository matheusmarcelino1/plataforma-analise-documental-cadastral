using AnaliseDocumental.Application.Abstractions.Messaging;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Application.Abstractions.Storage;
using AnaliseDocumental.Application.AnalisesDocumentais.Events;
using AnaliseDocumental.Domain.ValueObjects;

using AnaliseDocumentalEntity =
    global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Application.AnalisesDocumentais
    .Commands.CadastrarAnaliseDocumental;

public sealed class CadastrarAnaliseDocumentalHandler
{
    private readonly IArquivoStorage _arquivoStorage;
    private readonly IAnaliseDocumentalRepository _repository;
    private readonly IEventoPublisher _eventoPublisher;
    private readonly string _documentoRecebidoTopic;

    public CadastrarAnaliseDocumentalHandler(
        IArquivoStorage arquivoStorage,
        IAnaliseDocumentalRepository repository,
        IEventoPublisher eventoPublisher,
        string documentoRecebidoTopic)
    {
        _arquivoStorage = arquivoStorage;
        _repository = repository;
        _eventoPublisher = eventoPublisher;
        _documentoRecebidoTopic = documentoRecebidoTopic;
    }

    public async Task<Guid> HandleAsync(
        CadastrarAnaliseDocumentalCommand command,
        CancellationToken cancellationToken = default)
    {
        var cpf = new Cpf(command.Cpf);

        var email = new Email(command.Email);

        var chaveStorage =
            await _arquivoStorage.SalvarAsync(
                command.Arquivo,
                command.NomeArquivo,
                command.ContentType,
                cancellationToken);

        var arquivoDocumento =
            new ArquivoDocumento(
                command.NomeArquivo,
                chaveStorage,
                command.ContentType);

        var analise =
            new AnaliseDocumentalEntity(
                command.NomeCompleto,
                cpf,
                email,
                arquivoDocumento);

        await _repository.AdicionarAsync(
            analise,
            cancellationToken);

        var evento =
            new DocumentoRecebidoEvent(
                analise.Id,
                analise.Arquivo.ChaveStorage,
                analise.DataCriacao);

        await _eventoPublisher.PublicarAsync(
            _documentoRecebidoTopic,
            analise.Id.ToString(),
            evento,
            cancellationToken);

        return analise.Id;
    }
}