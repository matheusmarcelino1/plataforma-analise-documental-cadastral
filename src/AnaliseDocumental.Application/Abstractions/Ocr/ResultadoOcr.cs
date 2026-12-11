namespace AnaliseDocumental.Application.Abstractions.Ocr;

public sealed record ResultadoOcr(
    string Texto,
    double ConfiancaMedia
);