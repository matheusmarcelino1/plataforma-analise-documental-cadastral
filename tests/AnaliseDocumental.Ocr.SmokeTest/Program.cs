using AnaliseDocumental.Application.Abstractions.Ocr;
using AnaliseDocumental.Infrastructure.Ocr.Paddle;

var httpClient = new HttpClient
{
    BaseAddress = new Uri(
        "http://127.0.0.1:8001"),

    Timeout = TimeSpan.FromMinutes(5)
};

IOcrService ocrService =
    new PaddleOcrService(
        httpClient);

var caminhoArquivo =
    @"C:\Projetos\AnaliseDocumental\documento.pdf";

await using var arquivo =
    File.OpenRead(
        caminhoArquivo);

var resultado =
    await ocrService.ExtrairTextoAsync(
        arquivo,
        "documento.pdf");

Console.WriteLine(
    $"Quantidade de caracteres: {resultado.Texto.Length}");

Console.WriteLine(
    $"Confiança média: {resultado.ConfiancaMedia:F2}%");

Console.WriteLine(
    "PaddleOcrService funcionando.");