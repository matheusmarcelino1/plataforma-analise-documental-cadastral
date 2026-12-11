namespace AnaliseDocumental.Application.AnalisesDocumentais.Events;

public sealed record DocumentoRecebidoFalhaEvent(
    Guid? AnaliseId,
    string? ChaveStorage,
    DateTime? DataRecebimento,
    string? ChaveMensagem,
    string TopicoOrigem,
    int Partition,
    long Offset,
    int Tentativas,
    string TipoErro,
    string Motivo,
    DateTime DataFalha
);