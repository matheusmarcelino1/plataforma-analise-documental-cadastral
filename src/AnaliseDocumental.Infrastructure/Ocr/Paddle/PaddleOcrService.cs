using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using AnaliseDocumental.Application.Abstractions.Ocr;

namespace AnaliseDocumental.Infrastructure.Ocr.Paddle;

public sealed class PaddleOcrService : IOcrService
{
    private readonly HttpClient _httpClient;

    public PaddleOcrService(
        HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<ResultadoOcr> ExtrairTextoAsync(
        Stream arquivo,
        string nomeArquivo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(
            arquivo);

        if (string.IsNullOrWhiteSpace(
            nomeArquivo))
        {
            throw new ArgumentException(
                "O nome do arquivo é obrigatório.",
                nameof(nomeArquivo));
        }

        if (arquivo.CanSeek)
        {
            arquivo.Position = 0;
        }

        using var formulario =
            new MultipartFormDataContent();

        using var conteudoArquivo =
            new StreamContent(arquivo);

        conteudoArquivo.Headers.ContentType =
            new MediaTypeHeaderValue(
                ObterContentType(
                    nomeArquivo));

        formulario.Add(
            conteudoArquivo,
            "arquivo",
            nomeArquivo);

        using var response =
            await _httpClient.PostAsync(
                "/ocr",
                formulario,
                cancellationToken);

        var conteudoResposta =
            await response.Content
                .ReadAsStringAsync(
                    cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Erro ao executar PaddleOCR. " +
                $"HTTP {(int)response.StatusCode}. " +
                $"Resposta: {conteudoResposta}");
        }

        var resposta =
            JsonSerializer.Deserialize<PaddleOcrResponse>(
                conteudoResposta,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

        if (resposta is null)
        {
            throw new InvalidOperationException(
                "O serviço PaddleOCR retornou uma resposta inválida.");
        }

        if (string.IsNullOrWhiteSpace(
            resposta.Texto))
        {
            throw new InvalidOperationException(
                "O PaddleOCR não conseguiu extrair texto do documento.");
        }

        return new ResultadoOcr(
            resposta.Texto,
            resposta.ConfiancaMedia);
    }

    private static string ObterContentType(
        string nomeArquivo)
    {
        var extensao =
            Path.GetExtension(
                nomeArquivo)
            .ToLowerInvariant();

        return extensao switch
        {
            ".pdf" =>
                "application/pdf",

            ".png" =>
                "image/png",

            ".jpg" =>
                "image/jpeg",

            ".jpeg" =>
                "image/jpeg",

            _ =>
                "application/octet-stream"
        };
    }

    private sealed record PaddleOcrResponse(
        [property: JsonPropertyName("texto")]
        string Texto,

        [property: JsonPropertyName("confiancaMedia")]
        double ConfiancaMedia
    );
}