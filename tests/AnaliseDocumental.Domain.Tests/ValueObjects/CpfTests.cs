using AnaliseDocumental.Domain.Exceptions;
using AnaliseDocumental.Domain.ValueObjects;

namespace AnaliseDocumental.Domain.Tests.ValueObjects;

public class CpfTests
{
    [Fact]
    public void DeveCriarCpfValido()
    {
        var cpf = new Cpf("52998224725");

        Assert.Equal("52998224725", cpf.Valor);
    }

    [Fact]
    public void DeveRemoverCaracteresDeFormatacao()
    {
        var cpf = new Cpf("529.982.247-25");

        Assert.Equal("52998224725", cpf.Valor);
    }

    [Fact]
    public void DeveLancarExcecaoQuandoCpfForInvalido()
    {
        Assert.Throws<DomainException>(
            () => new Cpf("11111111111"));
    }

    [Fact]
    public void DeveConsiderarCpfsComMesmoValorIguais()
    {
        var cpf1 = new Cpf("529.982.247-25");
        var cpf2 = new Cpf("52998224725");

        Assert.Equal(cpf1, cpf2);
    }
}