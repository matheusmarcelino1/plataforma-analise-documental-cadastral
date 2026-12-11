namespace AnaliseDocumental.Application.Abstractions.Ocr;

public interface IOcrService
{
    Task<ResultadoOcr> ExtrairTextoAsync(
        Stream arquivo,
        string nomeArquivo,
        CancellationToken cancellationToken = default);
}