using AnaliseDocumental.Application.Abstractions.Ia;
using AnaliseDocumental.Application.Abstractions.Ocr;
using AnaliseDocumental.Infrastructure.Ia.Ollama;
using AnaliseDocumental.Infrastructure.Ocr.Paddle;

// -------------------------
// PaddleOCR
// -------------------------

var paddleHttpClient = new HttpClient
{
    BaseAddress = new Uri("http://127.0.0.1:8001"),
    Timeout = TimeSpan.FromMinutes(5)
};

IOcrService ocrService =
    new PaddleOcrService(
        paddleHttpClient);

// -------------------------
// Ollama
// -------------------------

var ollamaHttpClient = new HttpClient
{
    BaseAddress = new Uri("http://localhost:11434"),
    Timeout = TimeSpan.FromMinutes(5)
};

IAnaliseIaService iaService =
    new OllamaAnaliseIaService(
        ollamaHttpClient,
        "llama3:8b");

// -------------------------
// Documento
// -------------------------

var caminhoArquivo =
    @"C:\Projetos\AnaliseDocumental\documento.pdf";

await using var arquivo =
    File.OpenRead(
        caminhoArquivo);

// -------------------------
// OCR
// -------------------------

Console.WriteLine("Executando OCR...");

var resultadoOcr =
    await ocrService.ExtrairTextoAsync(
        arquivo,
        "documento.pdf");

Console.WriteLine(
    $"OCR concluído.");

Console.WriteLine(
    $"Caracteres extraídos: {resultadoOcr.Texto.Length}");

Console.WriteLine(
    $"Confiança média: {resultadoOcr.ConfiancaMedia:F2}%");

Console.WriteLine();

// -------------------------
// IA
// -------------------------

Console.WriteLine(
    "Enviando texto para o Ollama...");

// Valores fictícios apenas para validar
// a integração completa.
var resultadoIa =
    await iaService.AnalisarAsync(
        resultadoOcr.Texto,
        "NOME DE TESTE",
        "00000000000");

Console.WriteLine(
    "Análise da IA concluída.");

Console.WriteLine();

Console.WriteLine(
    $"Tipo documento: {resultadoIa.TipoDocumento}");

Console.WriteLine(
    $"Nome compatível: {resultadoIa.NomeCompativel}");

Console.WriteLine(
    $"CPF compatível: {resultadoIa.CpfCompativel}");

Console.WriteLine(
    $"Resumo: {resultadoIa.Resumo}");

Console.WriteLine(
    $"Observações: {resultadoIa.Observacoes}");

Console.WriteLine();

Console.WriteLine(
    "Pipeline PaddleOCR -> Ollama funcionando.");