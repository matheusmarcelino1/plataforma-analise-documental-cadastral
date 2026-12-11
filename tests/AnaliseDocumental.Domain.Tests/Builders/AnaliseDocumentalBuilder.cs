using AnaliseDocumental.Domain.ValueObjects;

using AnaliseDocumentalEntity =
    global::AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Domain.Tests.Builders;

public class AnaliseDocumentalBuilder
{
    private string _nomeCompleto = "Matheus Marcelino";
    private string _cpf = "52998224725";
    private string _email = "matheus@email.com";

    private string _nomeArquivo = "documento.pdf";
    private string _chaveStorage = "documentos/123/documento.pdf";
    private string _contentType = "application/pdf";

    public AnaliseDocumentalBuilder ComNome(string nomeCompleto)
    {
        _nomeCompleto = nomeCompleto;
        return this;
    }

    public AnaliseDocumentalBuilder ComCpf(string cpf)
    {
        _cpf = cpf;
        return this;
    }

    public AnaliseDocumentalBuilder ComEmail(string email)
    {
        _email = email;
        return this;
    }

    public AnaliseDocumentalBuilder ComArquivo(
        string nomeArquivo,
        string chaveStorage,
        string contentType)
    {
        _nomeArquivo = nomeArquivo;
        _chaveStorage = chaveStorage;
        _contentType = contentType;

        return this;
    }

    public AnaliseDocumentalEntity Build()
    {
        return new AnaliseDocumentalEntity(
            _nomeCompleto,
            new Cpf(_cpf),
            new Email(_email),
            new ArquivoDocumento(
                _nomeArquivo,
                _chaveStorage,
                _contentType));
    }
}