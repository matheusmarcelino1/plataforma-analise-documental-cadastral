namespace AnaliseDocumental.Application.AnalisesDocumentais
    .Commands.RegistrarResultadoOcr;

public sealed record RegistrarResultadoOcrCommand(
    Guid AnaliseId,
    string TextoExtraido,
    double ConfiancaOcr
);