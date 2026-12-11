using System.Text;
using Amazon.Textract;
using Amazon.Textract.Model;
using AnaliseDocumental.Application.Abstractions.Ocr;

namespace AnaliseDocumental.Infrastructure.Ocr.Textract;

public sealed class TextractOcrService : IOcrService
{
    private readonly IAmazonTextract _textract;

    public TextractOcrService(
        IAmazonTextract textract)
    {
        _textract = textract;
    }

    public async Task<ResultadoOcr> ExtrairTextoAsync(
    Stream arquivo,
    string nomeArquivo,
    CancellationToken cancellationToken = default)
    {
        var memoryStream = new MemoryStream();

        if (arquivo.CanSeek)
            arquivo.Position = 0;

        await arquivo.CopyToAsync(
            memoryStream,
            cancellationToken);

        memoryStream.Position = 0;

        var request =
            new DetectDocumentTextRequest
            {
                Document = new Document
                {
                    Bytes = memoryStream
                }
            };

        var response =
            await _textract.DetectDocumentTextAsync(
                request,
                cancellationToken);

        var linhas =
            response.Blocks
                .Where(x =>
                    x.BlockType == BlockType.LINE &&
                    !string.IsNullOrWhiteSpace(x.Text))
                .ToList();

        var texto =
            new StringBuilder();

        foreach (var linha in linhas)
            texto.AppendLine(linha.Text);

        var confiancas =
            linhas
                .Where(x => x.Confidence.HasValue)
                .Select(x => (double)x.Confidence!.Value)
                .ToList();

        var confiancaMedia =
            confiancas.Count > 0
                ? confiancas.Average()
                : 0;

        return new ResultadoOcr(
            texto.ToString().Trim(),
            confiancaMedia);
    }
}