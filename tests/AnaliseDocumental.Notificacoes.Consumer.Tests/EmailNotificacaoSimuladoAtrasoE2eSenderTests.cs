
using System.Collections.Generic;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class EmailNotificacaoSimuladoAtrasoE2eSenderTests
{
    private static Dictionary<string, string?> ValoresValidos() => new()
    {
        ["Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos"] = "40",
        ["Notificacoes:Consumer:PermitirIntegracaoE2e"] = "true",
        ["Notificacoes:Consumer:PermitirIntegracaoAws"] = "false",
        ["Notificacoes:Consumer:PermitirIntegracaoLocal"] = "false",
        ["Notificacoes:Email:Provedor"] = "Simulado",
        ["Notificacoes:Email:PermitirEnvioReal"] = "false",
        ["MongoDb:ConnectionString"] = "mongodb://127.0.0.1:27017/?replicaSet=rs0",
        ["MongoDb:DatabaseName"] = "analise_documental_e2e_123456789abc",
        ["Sqs:ServiceUrl"] = "http://127.0.0.1:9324",
        ["Sqs:QueueUrl"] = "http://localhost:9324/000000000000/ad-e2e-notificacoes-123456789abc-abcdef01"
    };

    private static bool Avaliar(
        Dictionary<string, string?> valores,
        bool desenvolvimento = true)
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(valores)
            .Build();

        var ambiente = new Mock<IHostEnvironment>();

        ambiente.SetupGet(x => x.EnvironmentName)
            .Returns(
                desenvolvimento
                    ? Environments.Development
                    : Environments.Production);

        return EmailNotificacaoSimuladoAtrasoE2eSender.Permite(
            config,
            ambiente.Object);
    }

    [Fact]
    public void Permite_ApenasConfiguracaoE2eLocalCompleta()
    {
        Assert.True(Avaliar(ValoresValidos()));

        Assert.False(
            Avaliar(
                ValoresValidos(),
                desenvolvimento: false));
    }

    [Theory]
    [InlineData("Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos", "39")]
    [InlineData("Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos", "0")]
    [InlineData("Notificacoes:Consumer:PermitirIntegracaoE2e", "false")]
    [InlineData("Notificacoes:Consumer:PermitirIntegracaoAws", "true")]
    [InlineData("Notificacoes:Consumer:PermitirIntegracaoLocal", "true")]
    [InlineData("Notificacoes:Email:Provedor", "SES")]
    [InlineData("Notificacoes:Email:PermitirEnvioReal", "true")]
    [InlineData("MongoDb:ConnectionString", "mongodb://servidor-remoto:27017")]
    [InlineData("MongoDb:DatabaseName", "analise_documental")]
    [InlineData("Sqs:ServiceUrl", "https://sqs.us-east-1.amazonaws.com")]
    [InlineData("Sqs:QueueUrl", "https://sqs.us-east-1.amazonaws.com/123456789123/producao")]
    [InlineData("Sqs:QueueUrl", "http://localhost:9324/000000000000/ad-e2e-notificacoes-outro-id-abcdef01")]
    public void Rejeita_ConfiguracoesForaDoE2eLocal(
        string chave,
        string valor)
    {
        var dados = ValoresValidos();

        dados[chave] = valor;

        Assert.False(Avaliar(dados));
    }
}
