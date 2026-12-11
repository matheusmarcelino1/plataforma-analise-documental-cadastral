using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.Exceptions;
using AnaliseDocumental.Domain.ValueObjects;

namespace AnaliseDocumental.Domain.Entities;

public sealed class AnaliseDocumental
{
    public Guid Id { get; private set; }

    public string NomeCompleto { get; private set; }

    public Cpf Cpf { get; private set; }

    public Email Email { get; private set; }

    public ArquivoDocumento Arquivo { get; private set; }

    public StatusProcessamento Status { get; private set; }

    public DateTime DataCriacao { get; private set; }

    public DateTime? DataAtualizacao { get; private set; }

    public string? TextoExtraido { get; private set; }

    public double? ConfiancaOcr { get; private set; }

    public DateTime? DataOcr { get; private set; }

    public ResultadoAnalise? ResultadoAnalise { get; private set; }

    public DateTime? DataAnaliseIa { get; private set; }

    public AnaliseDocumental(
        string nomeCompleto,
        Cpf cpf,
        Email email,
        ArquivoDocumento arquivo)
    {
        if (string.IsNullOrWhiteSpace(nomeCompleto))
        {
            throw new DomainException(
                "O nome completo é obrigatório.");
        }

        Id = Guid.NewGuid();
        NomeCompleto = nomeCompleto.Trim();

        Cpf = cpf
            ?? throw new ArgumentNullException(nameof(cpf));

        Email = email
            ?? throw new ArgumentNullException(nameof(email));

        Arquivo = arquivo
            ?? throw new ArgumentNullException(nameof(arquivo));

        Status = StatusProcessamento.PendenteProcessamento;
        DataCriacao = DateTime.UtcNow;
    }

    private AnaliseDocumental(
        Guid id,
        string nomeCompleto,
        Cpf cpf,
        Email email,
        ArquivoDocumento arquivo,
        StatusProcessamento status,
        DateTime dataCriacao,
        DateTime? dataAtualizacao,
        string? textoExtraido,
        double? confiancaOcr,
        DateTime? dataOcr,
        ResultadoAnalise? resultadoAnalise,
        DateTime? dataAnaliseIa)
    {
        Id = id;
        NomeCompleto = nomeCompleto;
        Cpf = cpf;
        Email = email;
        Arquivo = arquivo;
        Status = status;
        DataCriacao = dataCriacao;
        DataAtualizacao = dataAtualizacao;

        TextoExtraido = textoExtraido;
        ConfiancaOcr = confiancaOcr;
        DataOcr = dataOcr;

        ResultadoAnalise = resultadoAnalise;
        DataAnaliseIa = dataAnaliseIa;
    }

    public static AnaliseDocumental Reidratar(
        Guid id,
        string nomeCompleto,
        Cpf cpf,
        Email email,
        ArquivoDocumento arquivo,
        StatusProcessamento status,
        DateTime dataCriacao,
        DateTime? dataAtualizacao,
        string? textoExtraido,
        double? confiancaOcr,
        DateTime? dataOcr,
        ResultadoAnalise? resultadoAnalise = null,
        DateTime? dataAnaliseIa = null)
    {
        return new AnaliseDocumental(
            id,
            nomeCompleto,
            cpf,
            email,
            arquivo,
            status,
            dataCriacao,
            dataAtualizacao,
            textoExtraido,
            confiancaOcr,
            dataOcr,
            resultadoAnalise,
            dataAnaliseIa);
    }

    public void IniciarProcessamento()
    {
        // Permite que a mesma mensagem retome o processamento
        // sem gerar uma segunda transição de estado.
        if (Status == StatusProcessamento.Processando)
        {
            return;
        }

        if (Status != StatusProcessamento.PendenteProcessamento &&
            Status != StatusProcessamento.ErroProcessamento)
        {
            throw new DomainException(
                "A análise não pode iniciar o processamento no status atual.");
        }

        Status = StatusProcessamento.Processando;
        DataAtualizacao = DateTime.UtcNow;
    }

    public void RegistrarFalhaProcessamento()
    {
        // Evita mudança desnecessária se uma falha já foi registrada.
        if (Status == StatusProcessamento.ErroProcessamento)
        {
            return;
        }

        if (Status != StatusProcessamento.Processando)
        {
            throw new DomainException(
                "Somente uma análise em processamento pode ser marcada como falha.");
        }

        // Preserva eventual OCR parcial para retomada posterior.
        Status = StatusProcessamento.ErroProcessamento;
        DataAtualizacao = DateTime.UtcNow;
    }

    public void RegistrarResultadoOcr(
        string textoExtraido,
        double confiancaOcr)
    {
        if (Status != StatusProcessamento.Processando)
        {
            throw new DomainException(
                "O resultado do OCR só pode ser registrado durante o processamento.");
        }

        if (string.IsNullOrWhiteSpace(textoExtraido))
        {
            throw new DomainException(
                "O texto extraído pelo OCR é obrigatório.");
        }

        if (confiancaOcr < 0 || confiancaOcr > 100)
        {
            throw new DomainException(
                "A confiança do OCR deve estar entre 0 e 100.");
        }

        TextoExtraido = textoExtraido.Trim();
        ConfiancaOcr = confiancaOcr;
        DataOcr = DateTime.UtcNow;
        DataAtualizacao = DateTime.UtcNow;
    }

    public void ConcluirAnalise(
        ResultadoAnalise resultadoAnalise)
    {
        if (Status == StatusProcessamento.Concluido)
        {
            return;
        }

        if (Status != StatusProcessamento.Processando)
        {
            throw new DomainException(
                "A análise só pode ser concluída durante o processamento.");
        }

        if (TextoExtraido is null)
        {
            throw new DomainException(
                "A análise não pode ser concluída sem resultado de OCR.");
        }

        ResultadoAnalise = resultadoAnalise
            ?? throw new ArgumentNullException(nameof(resultadoAnalise));

        DataAnaliseIa = DateTime.UtcNow;
        Status = StatusProcessamento.Concluido;
        DataAtualizacao = DateTime.UtcNow;
    }
}
