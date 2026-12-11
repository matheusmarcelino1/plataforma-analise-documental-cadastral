namespace AnaliseDocumental.Application.AnalisesDocumentais
    .Commands.CadastrarAnaliseDocumental;

public sealed record CadastrarAnaliseDocumentalCommand(
    string NomeCompleto,
    string Cpf,
    string Email,
    Stream Arquivo,
    string NomeArquivo,
    string ContentType
);