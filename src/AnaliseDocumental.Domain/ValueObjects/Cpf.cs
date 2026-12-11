using AnaliseDocumental.Domain.Exceptions;

namespace AnaliseDocumental.Domain.ValueObjects;

public sealed record Cpf
{
    public string Valor { get; }

    public Cpf(string valor)
    {
        var cpfNormalizado = Normalizar(valor);

        if (!EhValido(cpfNormalizado))
            throw new DomainException("CPF inválido.");

        Valor = cpfNormalizado;
    }

    private static string Normalizar(string valor)
    {
        return new string(valor.Where(char.IsDigit).ToArray());
    }

    private static bool EhValido(string cpf)
    {
        if (cpf.Length != 11)
            return false;

        if (cpf.Distinct().Count() == 1)
            return false;

        return ValidarDigitosVerificadores(cpf);
    }

    private static bool ValidarDigitosVerificadores(string cpf)
    {
        var numeros = cpf
            .Select(c => c - '0')
            .ToArray();

        var soma = 0;

        for (var i = 0; i < 9; i++)
            soma += numeros[i] * (10 - i);

        var resto = soma % 11;

        var primeiroDigito =
            resto < 2 ? 0 : 11 - resto;

        if (numeros[9] != primeiroDigito)
            return false;

        soma = 0;

        for (var i = 0; i < 10; i++)
            soma += numeros[i] * (11 - i);

        resto = soma % 11;

        var segundoDigito =
            resto < 2 ? 0 : 11 - resto;

        return numeros[10] == segundoDigito;
    }
}