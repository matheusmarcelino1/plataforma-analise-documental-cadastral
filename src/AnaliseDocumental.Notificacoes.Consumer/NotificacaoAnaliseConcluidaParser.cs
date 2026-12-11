using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Events;

namespace AnaliseDocumental.Notificacoes.Consumer;

public static class NotificacaoAnaliseConcluidaParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static NotificacaoAnaliseConcluida Parse(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo))
        {
            throw new ArgumentException(
                "Corpo da mensagem SQS vazio.",
                nameof(corpo));
        }

        var evento = JsonSerializer.Deserialize<NotificacaoAnaliseConcluida>(
            corpo,
            JsonOptions);

        if (evento is null ||
            evento.EventoId == Guid.Empty ||
            evento.AnaliseId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "Evento de notificacao invalido.");
        }

        return evento;
    }
}
