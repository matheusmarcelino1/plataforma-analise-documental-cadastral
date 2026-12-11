using System.Text.Json;
using AnaliseDocumental.Notificacoes.Consumer;
using Xunit;

namespace AnaliseDocumental.Notificacoes.Consumer.Tests;

public sealed class NotificacaoAnaliseConcluidaParserTests
{
    [Fact]
    public void Parse_ComJsonValido_DeveRetornarEvento()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();

        var json = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });

        var resultado = NotificacaoAnaliseConcluidaParser.Parse(json);

        Assert.Equal(eventoId, resultado.EventoId);
        Assert.Equal(analiseId, resultado.AnaliseId);
    }

    [Fact]
    public void Parse_ComPropriedadesMaiusculas_DeveAceitar()
    {
        var eventoId = Guid.NewGuid();
        var analiseId = Guid.NewGuid();

        var json = JsonSerializer.Serialize(new
        {
            EventoId = eventoId,
            AnaliseId = analiseId,
            DataConclusaoUtc = DateTime.UtcNow
        });

        var resultado = NotificacaoAnaliseConcluidaParser.Parse(json);

        Assert.Equal(eventoId, resultado.EventoId);
        Assert.Equal(analiseId, resultado.AnaliseId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_ComCorpoVazio_DeveRejeitar(string? corpo)
    {
        Assert.Throws<ArgumentException>(() =>
            NotificacaoAnaliseConcluidaParser.Parse(corpo));
    }

    [Fact]
    public void Parse_ComJsonMalformado_DeveRejeitar()
    {
        Assert.Throws<JsonException>(() =>
            NotificacaoAnaliseConcluidaParser.Parse(
                "TESTE_DLQ_INVALIDO"));
    }

    [Fact]
    public void Parse_ComJsonNull_DeveRejeitar()
    {
        Assert.Throws<InvalidOperationException>(() =>
            NotificacaoAnaliseConcluidaParser.Parse("null"));
    }

    [Theory]
    [InlineData("EventoId")]
    [InlineData("AnaliseId")]
    public void Parse_ComIdentificadorVazio_DeveRejeitar(string campo)
    {
        var eventoId = campo == "EventoId"
            ? Guid.Empty
            : Guid.NewGuid();

        var analiseId = campo == "AnaliseId"
            ? Guid.Empty
            : Guid.NewGuid();

        var json = JsonSerializer.Serialize(new
        {
            eventoId,
            analiseId,
            dataConclusaoUtc = DateTime.UtcNow
        });

        Assert.Throws<InvalidOperationException>(() =>
            NotificacaoAnaliseConcluidaParser.Parse(json));
    }
}
