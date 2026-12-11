using AnaliseDocumental.Application.Abstractions.Storage;

namespace AnaliseDocumental.Infrastructure.Storage.Local;

public sealed class LocalArquivoStorage : IArquivoStorage
{
    private readonly string _diretorioBase;

    public LocalArquivoStorage(string diretorioBase)
    {
        _diretorioBase = diretorioBase;
    }

    public Task<Stream> BuscarAsync(
    string chaveStorage,
    CancellationToken cancellationToken = default)
    {
        var caminhoCompleto =
            Path.Combine(
                _diretorioBase,
                chaveStorage);

        Stream stream =
            File.OpenRead(caminhoCompleto);

        return Task.FromResult(stream);
    }

    public async Task<string> SalvarAsync(
        Stream arquivo,
        string nomeArquivo,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_diretorioBase);

        var identificador = Guid.NewGuid().ToString("N");

        var chaveStorage = Path.Combine(
            "documentos",
            identificador,
            nomeArquivo);

        var caminhoCompleto = Path.Combine(
            _diretorioBase,
            chaveStorage);

        var diretorioArquivo =
            Path.GetDirectoryName(caminhoCompleto)!;

        Directory.CreateDirectory(diretorioArquivo);

        await using var fileStream =
            File.Create(caminhoCompleto);

        await arquivo.CopyToAsync(
            fileStream,
            cancellationToken);

        return chaveStorage.Replace("\\", "/");
    }
}