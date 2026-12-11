namespace AnaliseDocumental.Api.Contracts.AnalisesDocumentais;

public sealed class CadastrarAnaliseDocumentalRequest
{
    public string NomeCompleto { get; set; } = string.Empty;

    public string Cpf { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public IFormFile Arquivo { get; set; } = default!;
}