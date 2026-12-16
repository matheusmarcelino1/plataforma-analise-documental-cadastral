using AnaliseDocumental.Notificacoes.Consumer;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class PoliticaExecucaoConsumerAmbienteTests
{
    private const string Mongo = "mongodb://127.0.0.1:27017/?replicaSet=rs0";
    private const string Banco = "analise_documental_aws_sqs_012345abcdef";
    private const string Endpoint = "https://sqs.sa-east-1.amazonaws.com";
    private const string Conta = "123456789012";
    private const string NomeFila = "ad-homologacao-fedcba987654";
    private const string Fila = Endpoint + "/" + Conta + "/" + NomeFila;

    [Theory]
    [InlineData("valido", true)]
    [InlineData("producao", false)]
    [InlineData("sem-development", false)]
    [InlineData("sem-aws", false)]
    [InlineData("sem-homologacao", false)]
    [InlineData("integracao-local", false)]
    [InlineData("e2e-local", false)]
    [InlineData("ses", false)]
    [InlineData("envio-real", false)]
    [InlineData("sem-provedor", false)]
    [InlineData("banco-principal", false)]
    [InlineData("banco-invalido", false)]
    [InlineData("mongo-remoto", false)]
    [InlineData("endpoint-local", false)]
    [InlineData("regiao-diferente", false)]
    [InlineData("conta-diferente", false)]
    [InlineData("fila-diferente", false)]
    [InlineData("fila-fora-homologacao", false)]
    [InlineData("fila-com-query", false)]
    public void HomologacaoAws_ValidaIsolamento(string cenario, bool esperado)
    {
        var resultado = PoliticaExecucaoConsumerAmbiente.Permite(
            desenvolvimento: cenario != "sem-development" && cenario != "producao",
            producao: cenario == "producao",
            banco: cenario switch
            {
                "banco-principal" => "analise_documental",
                "banco-invalido" => Banco + "x",
                _ => Banco
            },
            endpointSqs: cenario == "endpoint-local" ? "http://127.0.0.1:9324" : Endpoint,
            fila: cenario switch
            {
                "fila-diferente" => Endpoint + "/" + Conta + "/ad-homologacao-aaaaaaaaaaaa",
                "fila-fora-homologacao" => Endpoint + "/" + Conta + "/fila-producao",
                "fila-com-query" => Fila + "?x=1",
                _ => Fila
            },
            permitirIntegracaoLocal: cenario == "integracao-local",
            permitirIntegracaoE2e: cenario == "e2e-local",
            provedorEmail: cenario switch
            {
                "ses" => "SES",
                "sem-provedor" => null,
                _ => "Simulado"
            },
            permitirEnvioReal: cenario == "envio-real",
            conexaoMongo: cenario == "mongo-remoto" ? "mongodb://mongo.example:27017" : Mongo,
            permitirAws: cenario != "sem-aws",
            permitirHomologacaoAws: cenario != "sem-homologacao",
            regiaoAws: cenario == "regiao-diferente" ? "us-east-1" : "sa-east-1",
            contaAws: cenario == "conta-diferente" ? "999999999999" : Conta,
            nomeFilaAws: cenario == "fila-fora-homologacao" ? "fila-producao" : NomeFila);

        Assert.Equal(esperado, resultado);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void E2eLocal_NaoAutorizaClienteAws(
        bool permitirAws, bool permitirHomologacaoAws, bool esperado)
    {
        Assert.Equal(esperado, PoliticaExecucaoConsumerAmbiente.Permite(
            true, false, "analise_documental_e2e_012345abcdef",
            "http://127.0.0.1:9324",
            "http://127.0.0.1:9324/000000000000/ad-e2e-notificacoes-012345abcdef-1234abcd",
            false, true, "Simulado", false, Mongo,
            permitirAws, permitirHomologacaoAws, "sa-east-1", Conta, NomeFila));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ProducaoAws_PreservaRestricoes(bool homologacao, bool esperado)
    {
        Assert.Equal(esperado, PoliticaExecucaoConsumerAmbiente.Permite(
            false, true, "analise_documental", Endpoint, Fila,
            false, false, "Simulado", false, Mongo,
            true, homologacao, "sa-east-1", Conta, NomeFila));
    }
}
