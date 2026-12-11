namespace AnaliseDocumental.Application.Abstractions.Ia;

public interface IAnaliseIaService
{
    Task<ResultadoAnaliseIa> AnalisarAsync(
        string textoExtraido,
        string nomeEsperado,
        string cpfEsperado,
        CancellationToken cancellationToken = default,
        double? confiancaOcr = null);
}