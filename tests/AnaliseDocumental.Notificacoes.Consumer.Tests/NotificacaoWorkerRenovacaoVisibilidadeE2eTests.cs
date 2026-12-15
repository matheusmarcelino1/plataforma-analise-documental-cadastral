using Amazon.SQS;
using AnaliseDocumental.Notificacoes.Consumer.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoWorkerRenovacaoVisibilidadeE2eTests
{
    private static Dictionary<string, string?> ConfiguracaoValida() => new()
    {
        ["Sqs:QueueUrl"] = "http://localhost:9324/000000000000/ad-e2e-notificacoes-123456789abc-abcdef01",
        ["Sqs:ServiceUrl"] = "http://127.0.0.1:9324",
        ["MongoDb:ConnectionString"] = "mongodb://127.0.0.1:27017/?replicaSet=rs0",
        ["MongoDb:DatabaseName"] = "analise_documental_e2e_123456789abc",
        ["Notificacoes:Consumer:PermitirIntegracaoE2e"] = "true",
        ["Notificacoes:Consumer:PermitirIntegracaoLocal"] = "false",
        ["Notificacoes:Consumer:PermitirIntegracaoAws"] = "false",
        ["Notificacoes:Email:Provedor"] = "Simulado",
        ["Notificacoes:Email:PermitirEnvioReal"] = "false",
        ["Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos"] = "40",
        ["Notificacoes:Consumer:RenovarVisibilidadeE2e"] = "true"
    };

    private static Worker Criar(
        Dictionary<string, string?> dados,
        bool desenvolvimento = true)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(dados).Build();
        var ambiente = new Mock<IHostEnvironment>();
        ambiente.SetupGet(x => x.EnvironmentName)
            .Returns(desenvolvimento ? Environments.Development : Environments.Production);
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        return new Worker(new Mock<IAmazonSQS>().Object,
            services.GetRequiredService<IServiceScopeFactory>(),
            config, NullLogger<Worker>.Instance, ambiente.Object);
    }

    [Fact]
    public void RenovacaoComPoliticaE2eCompleta_DeveSerAceita()
    {
        using var worker = Criar(ConfiguracaoValida());
        Assert.NotNull(worker);
    }

    [Fact]
    public void RenovacaoDesativada_DeveManterComportamentoPadrao()
    {
        var dados = new Dictionary<string, string?>
        {
            ["Sqs:QueueUrl"] = "fila-ficticia-teste"
        };
        using var worker = Criar(dados, desenvolvimento: false);
        Assert.NotNull(worker);
    }

    [Fact]
    public void RenovacaoEmProducao_DeveSerBloqueada()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Criar(ConfiguracaoValida(), desenvolvimento: false));
    }

    [Theory]
    [InlineData("Notificacoes:Consumer:PermitirIntegracaoE2e", "false")]
    [InlineData("Notificacoes:Consumer:PermitirIntegracaoAws", "true")]
    [InlineData("Notificacoes:Email:Provedor", "SES")]
    [InlineData("Notificacoes:Email:PermitirEnvioReal", "true")]
    [InlineData("Notificacoes:Consumer:AtrasoEmailSimuladoE2eSegundos", "0")]
    [InlineData("MongoDb:DatabaseName", "analise_documental")]
    [InlineData("Sqs:ServiceUrl", "https://sqs.us-east-1.amazonaws.com")]
    [InlineData("Sqs:QueueUrl", "http://localhost:9324/000000000000/fila-producao")]
    public void RenovacaoForaDaPolitica_DeveSerBloqueada(
        string chave, string valor)
    {
        var dados = ConfiguracaoValida();
        dados[chave] = valor;
        Assert.Throws<InvalidOperationException>(() => Criar(dados));
    }
}
