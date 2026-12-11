namespace AnaliseDocumental.Application.AnalisesDocumentais
    .Commands.IniciarProcessamento;

public sealed record IniciarProcessamentoCommand(
    Guid AnaliseId
);