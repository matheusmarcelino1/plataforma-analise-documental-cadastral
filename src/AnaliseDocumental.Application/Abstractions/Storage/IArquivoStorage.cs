namespace AnaliseDocumental.Application.Abstractions.Storage;

public interface IArquivoStorage
{
    Task<string> SalvarAsync(
        Stream arquivo,
        string nomeArquivo,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<Stream> BuscarAsync(
        string chaveStorage,
        CancellationToken cancellationToken = default);
}