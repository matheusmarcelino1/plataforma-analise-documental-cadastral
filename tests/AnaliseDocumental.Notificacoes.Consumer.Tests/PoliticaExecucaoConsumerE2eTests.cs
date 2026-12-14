using AnaliseDocumental.Notificacoes.Consumer;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class PoliticaExecucaoConsumerE2eTests
{
    private const string Banco =
        "analise_documental_e2e_f2e81102d8d5";

    private const string Endpoint =
        "http://127.0.0.1:9324";

    private const string Fila =
        "http://localhost:9324/000000000000/" +
        "ad-e2e-notificacoes-f2e81102d8d5-dd863aa5";

    private static bool Permite(
        bool desenvolvimento = true,
        string banco = Banco,
        string endpoint = Endpoint,
        string fila = Fila,
        bool autorizado = true,
        string provedor = "Simulado",
        bool envioReal = false,
        string? conexaoMongo = "mongodb://127.0.0.1:27017/?replicaSet=rs0")
    {
        return PoliticaExecucaoConsumerE2e.Permite(
            desenvolvimento,
            banco,
            endpoint,
            fila,
            autorizado,
            provedor,
            envioReal,
            conexaoMongo);
    }

    [Fact]
    public void AmbienteIsoladoAutorizado_DevePermitir()
    {
        Assert.True(Permite());
    }

    [Fact]
    public void Producao_DeveBloquear()
    {
        Assert.False(Permite(desenvolvimento: false));
    }

    [Fact]
    public void SemAutorizacaoExplicita_DeveBloquear()
    {
        Assert.False(Permite(autorizado: false));
    }

    [Fact]
    public void EnvioReal_DeveBloquear()
    {
        Assert.False(Permite(envioReal: true));
    }

    [Fact]
    public void ProvedorSes_DeveBloquear()
    {
        Assert.False(Permite(provedor: "Ses"));
    }

    [Fact]
    public void BancoPrincipal_DeveBloquear()
    {
        Assert.False(Permite(banco: "analise_documental"));
    }

    [Fact]
    public void OutroBanco_DeveBloquear()
    {
        Assert.False(Permite(
            banco: "analise_documental_e2e_aaaaaaaaaaaa"));
    }

    [Fact]
    public void EndpointExterno_DeveBloquear()
    {
        Assert.False(Permite(
            endpoint: "https://sqs.us-east-1.amazonaws.com"));
    }

    [Fact]
    public void FilaPrincipal_DeveBloquear()
    {
        Assert.False(Permite(
            fila: "http://localhost:9324/000000000000/" +
                  "analise-documental-notificacoes"));
    }

    [Fact]
    public void FilaComOutroIdentificador_DeveBloquear()
    {
        Assert.False(Permite(
            fila: "http://localhost:9324/000000000000/" +
                  "ad-e2e-notificacoes-aaaaaaaaaaaa-dd863aa5"));
    }

    [Fact]
    public void FilaComParametrosExtras_DeveBloquear()
    {
        Assert.False(Permite(fila: Fila + "?debug=1"));
    }

    [Fact]
    public void HostExterno_DeveBloquear()
    {
        Assert.False(Permite(
            fila: "http://example.com:9324/000000000000/" +
                  "ad-e2e-notificacoes-f2e81102d8d5-dd863aa5"));
    }

    [Fact]
    public void PortaErrada_DeveBloquear()
    {
        Assert.False(Permite(
            fila: "http://localhost:9999/000000000000/" +
                  "ad-e2e-notificacoes-f2e81102d8d5-dd863aa5"));
    }

    [Fact]
    public void CredenciaisNaUrl_DevemBloquear()
    {
        Assert.False(Permite(
            fila: "http://usuario:senha@localhost:9324/000000000000/" +
                  "ad-e2e-notificacoes-f2e81102d8d5-dd863aa5"));
    }

    [Theory]
    [InlineData("mongodb://mongo.exemplo.com:27017/?replicaSet=rs0")]
    [InlineData("mongodb://127.0.0.1:27018/?replicaSet=rs0")]
    [InlineData("mongodb://localhost:27017/?replicaSet=rs0")]
    [InlineData("mongodb://127.0.0.1:27017/")]
    [InlineData("mongodb://127.0.0.1:27017/?replicaSet=rs0&tls=true")]
    [InlineData("mongodb://usuario:senha@127.0.0.1:27017/?replicaSet=rs0")]
    [InlineData("mongodb+srv://cluster.exemplo.com/")]
    [InlineData("")]
    [InlineData(null)]
    public void MongoDiferenteDoAmbienteLocal_DeveBloquear(
        string? conexao)
    {
        Assert.False(Permite(conexaoMongo: conexao));
    }

    [Fact]
    public void MongoLocalExato_DevePermitir()
    {
        Assert.True(Permite(
            conexaoMongo:
                "mongodb://127.0.0.1:27017/?replicaSet=rs0"));
    }
}