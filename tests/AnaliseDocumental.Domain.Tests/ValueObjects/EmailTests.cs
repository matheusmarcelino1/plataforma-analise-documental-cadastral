using AnaliseDocumental.Domain.Exceptions;
using AnaliseDocumental.Domain.ValueObjects;

namespace AnaliseDocumental.Domain.Tests.ValueObjects;

public class EmailTests
{
    [Fact]
    public void DeveCriarEmailValido()
    {
        var email = new Email("matheus@email.com");

        Assert.Equal("matheus@email.com", email.Valor);
    }

    [Fact]
    public void DeveNormalizarEmail()
    {
        var email = new Email("   MATHEUS@EMAIL.COM   ");

        Assert.Equal("matheus@email.com", email.Valor);
    }

    [Fact]
    public void DeveLancarExcecaoQuandoEmailForInvalido()
    {
        Assert.Throws<DomainException>(
            () => new Email("email-invalido"));
    }

    [Fact]
    public void DeveConsiderarEmailsComMesmoValorIguais()
    {
        var email1 = new Email("MATHEUS@EMAIL.COM");
        var email2 = new Email("matheus@email.com");

        Assert.Equal(email1, email2);
    }
}