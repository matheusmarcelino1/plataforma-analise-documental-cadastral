using System.Net;
using System.Text;
using System.Text.Json;
using AnaliseDocumental.Infrastructure.Ia.Ollama;
using Xunit;

namespace AnaliseDocumental.Infrastructure.Tests.Ia.Ollama;

public sealed class OllamaAnaliseIaServiceTests
{
    private const string RespostaValida = """
    {
      "tipoDocumento": "Ficha Cadastral",
      "nomeEncontrado": "Pessoa Teste",
      "cpfEncontrado": "12345678909",
      "qualidadeDocumento": "Alta",
      "documentoLegivel": true,
      "informacoesAusentes": [],
      "inconsistencias": [],
      "resumo": "Ficha cadastral de teste.",
      "observacoes": ""
    }
    """;

    [Fact]
    public async Task DeveEnviarSchemaETemperaturaZero()
    {
        var handler = new RespostaOllamaHandler(RespostaValida);
        var service = CriarService(handler);

        var resultado = await service.AnalisarAsync(
            "NOME PESSOA TESTE CPF 123.456.789-09",
            "Pessoa Teste",
            "12345678909",
            confiancaOcr: 99.69);

        Assert.Equal("Ficha Cadastral", resultado.TipoDocumento);
        Assert.Equal("Pessoa Teste", resultado.NomeEncontrado);

        Assert.NotNull(handler.ConteudoRequisicao);

        using var requisicao = JsonDocument.Parse(
            handler.ConteudoRequisicao!);

        var raiz = requisicao.RootElement;

        Assert.False(raiz.GetProperty("stream").GetBoolean());

        Assert.Equal(
            0,
            raiz.GetProperty("options")
                .GetProperty("temperature")
                .GetDouble());

        Assert.Equal(
            "object",
            raiz.GetProperty("format")
                .GetProperty("type")
                .GetString());

        var required = raiz.GetProperty("format")
            .GetProperty("required")
            .EnumerateArray()
            .Select(x => x.GetString())
            .ToArray();

        Assert.Contains("tipoDocumento", required);
        Assert.Contains("resumo", required);
    }

    [Fact]
    public async Task DeveRecusarTipoDocumentoVazio()
    {
        const string resposta = """
        {
          "tipoDocumento": "",
          "nomeEncontrado": null,
          "cpfEncontrado": null,
          "qualidadeDocumento": "Indeterminada",
          "documentoLegivel": null,
          "informacoesAusentes": [],
          "inconsistencias": [],
          "resumo": "Texto insuficiente.",
          "observacoes": ""
        }
        """;

        var service = CriarService(
            new RespostaOllamaHandler(resposta));

        var erro = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AnalisarAsync(
                "TEXTO DE TESTE",
                "Pessoa Teste",
                "12345678909"));

        Assert.Contains("tipo do documento", erro.Message);
    }

    [Fact]
    public async Task DeveRecusarJsonMalformado()
    {
        var service = CriarService(
            new RespostaOllamaHandler(
                """{"tipoDocumento":"""));

        var erro = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AnalisarAsync(
                "TEXTO DE TESTE",
                "Pessoa Teste",
                "12345678909"));

        Assert.Contains("JSON inválido", erro.Message);
    }

    [Fact]
    public async Task NaoDevePersistirAfirmacaoDeAutenticidadeNoResumo()
    {
        const string resposta = """
        {
          "tipoDocumento": "CNH",
          "nomeEncontrado": "Pessoa Teste",
          "cpfEncontrado": null,
          "qualidadeDocumento": "Alta",
          "documentoLegivel": true,
          "informacoesAusentes": [],
          "inconsistencias": [],
          "resumo": "Esta CNH é válida e autêntica.",
          "observacoes": "Documento autêntico."
        }
        """;

        var service = CriarService(
            new RespostaOllamaHandler(resposta));

        var resultado = await service.AnalisarAsync(
            "CARTEIRA NACIONAL DE HABILITACAO",
            "Pessoa Teste",
            "12345678909");

        Assert.Contains("não verificadas", resultado.Resumo);
        Assert.Equal(string.Empty, resultado.Observacoes);
    }

    [Fact]
    public async Task DeveAceitarTipoDocumentoNaoIdentificado()
    {
        var resposta = RespostaValida.Replace(
            "Ficha Cadastral",
            "Não identificado");

        var service = CriarService(
            new RespostaOllamaHandler(resposta));

        var resultado = await service.AnalisarAsync(
            "TEXTO DE TESTE",
            "Pessoa Teste",
            "12345678909");

        Assert.Equal("Não identificado", resultado.TipoDocumento);
    }

    private static OllamaAnaliseIaService CriarService(
        HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:11434")
        };

        return new OllamaAnaliseIaService(
            httpClient,
            "llama3:8b");
    }

    private sealed class RespostaOllamaHandler : HttpMessageHandler
    {
        private readonly string _resultadoJson;

        public string? ConteudoRequisicao { get; private set; }

        public RespostaOllamaHandler(string resultadoJson)
        {
            _resultadoJson = resultadoJson;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/generate", request.RequestUri?.AbsolutePath);

            ConteudoRequisicao =
                await request.Content!.ReadAsStringAsync(cancellationToken);

            var corpo = JsonSerializer.Serialize(
                new
                {
                    response = _resultadoJson,
                    done = true,
                    done_reason = "stop"
                });

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    corpo,
                    Encoding.UTF8,
                    "application/json")
            };
        }
    }
}
