namespace AnaliseDocumental.Application.AnalisesDocumentais.Events;

public sealed record DocumentoRecebidoEvent(
    Guid AnaliseId,
    string ChaveStorage,
    DateTime DataRecebimento
);