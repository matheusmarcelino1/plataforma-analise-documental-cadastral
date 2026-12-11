using System.Text.Json;
using AnaliseDocumental.Application.Abstractions.Messaging;
using Confluent.Kafka;

namespace AnaliseDocumental.Infrastructure.Messaging.Kafka;

public sealed class KafkaEventoPublisher : IEventoPublisher
{
    private readonly IProducer<string, string> _producer;

    public KafkaEventoPublisher(
        IProducer<string, string> producer)
    {
        _producer = producer;
    }

    public async Task PublicarAsync<T>(
        string topico,
        string chave,
        T evento,
        CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(evento);

        var mensagem = new Message<string, string>
        {
            Key = chave,
            Value = json
        };

        await _producer.ProduceAsync(
            topico,
            mensagem,
            cancellationToken);
    }
}