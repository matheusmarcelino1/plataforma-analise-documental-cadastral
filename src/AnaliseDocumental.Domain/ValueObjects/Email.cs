using System.Net.Mail;
using AnaliseDocumental.Domain.Exceptions;

namespace AnaliseDocumental.Domain.ValueObjects;

public sealed record Email
{
    public string Valor { get; }

    public Email(string valor)
    {
        var emailNormalizado = Normalizar(valor);

        if (!EhValido(emailNormalizado))
            throw new DomainException("E-mail inválido.");

        Valor = emailNormalizado;
    }

    private static string Normalizar(string valor)
    {
        return valor
            .Trim()
            .ToLowerInvariant();
    }

    private static bool EhValido(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        try
        {
            var endereco = new MailAddress(email);

            return endereco.Address == email;
        }
        catch
        {
            return false;
        }
    }
}