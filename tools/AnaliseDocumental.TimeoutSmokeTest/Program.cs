using System.Text.Json;
using AnaliseDocumental.Application.Notificacoes.Email;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using MongoDB.Bson;
using MongoDB.Driver;

var nomeBanco = "ad_timeout_smoke_" + Guid.NewGuid().ToString("N");

var cliente = new MongoClient(
    "mongodb://localhost:27017/?replicaSet=rs0");

var banco = cliente.GetDatabase(nomeBanco);

var controle = new ControleEnvioNotificacaoMongoStore(banco);
var store = new StoreFalso();
var email = new EmailTimeoutFalso();

var processor = new NotificacaoConsumerProcessor(
    store,
    email,
    controle);

var eventoId = Guid.NewGuid();
var analiseId = Guid.NewGuid();

var mensagem = JsonSerializer.Serialize(new
{
    eventoId,
    analiseId,
    dataConclusaoUtc = DateTime.UtcNow
});

try
{
    Console.WriteLine("1. Simulando timeout no primeiro envio...");

    var timeoutDetectado = false;

    try
    {
        await processor.ProcessarAsync(
            mensagem,
            CancellationToken.None);
    }
    catch (TimeoutException)
    {
        timeoutDetectado = true;
    }

    Console.WriteLine("2. Simulando expiracao da reserva...");

    var colecaoTemporaria = banco.GetCollection<BsonDocument>(
        "controle_envio_notificacoes_teste");

    var expiracao = await colecaoTemporaria.UpdateOneAsync(
        Builders<BsonDocument>.Filter.And(
            Builders<BsonDocument>.Filter.Eq(
                "_id",
                eventoId.ToString("D")),
            Builders<BsonDocument>.Filter.Eq(
                "Estado",
                "EnvioIniciado")),
        Builders<BsonDocument>.Update.Set(
            "ReservaExpiraEmUtc",
            DateTime.UtcNow.AddMinutes(-1)));

    if (expiracao.ModifiedCount != 1)
    {
        throw new Exception(
            "Nao foi possivel simular a expiracao da reserva.");
    }

    Console.WriteLine("3. Tentando processar apos expiracao...");

    var conciliacaoExigida = false;

    try
    {
        await processor.ProcessarAsync(
            mensagem,
            CancellationToken.None);
    }
    catch (NotificacaoRequerConciliacaoException)
    {
        conciliacaoExigida = true;
    }

    Console.WriteLine("4. Consultando MongoDB...");

    var colecao = banco.GetCollection<BsonDocument>(
        "controle_envio_notificacoes_teste");

    var documento = await colecao
        .Find(Builders<BsonDocument>.Filter.Eq(
            "_id",
            eventoId.ToString("D")))
        .FirstOrDefaultAsync();

    var estadoPreservado =
        documento is not null &&
        documento["Estado"].AsString == "EnvioIniciado";

    var semConfirmacao =
        documento is not null &&
        !documento.Contains("ConfirmadoEmUtc");

    var semMessageId =
        documento is not null &&
        !documento.Contains("IdentificadorProvedor");

    var envioUnico = email.Tentativas == 1;

    Console.WriteLine();
    Console.WriteLine("===== RESULTADO =====");
    Console.WriteLine($"Timeout detectado: {timeoutDetectado}");
    Console.WriteLine($"Conciliacao exigida: {conciliacaoExigida}");
    Console.WriteLine($"Estado preservado: {estadoPreservado}");
    Console.WriteLine($"Sem confirmacao indevida: {semConfirmacao}");
    Console.WriteLine($"Sem MessageId ficticio: {semMessageId}");
    Console.WriteLine($"Envio executado uma unica vez: {envioUnico}");

    if (!timeoutDetectado ||
        !conciliacaoExigida ||
        !estadoPreservado ||
        !semConfirmacao ||
        !semMessageId ||
        !envioUnico ||
        store.Registros != 0)
    {
        throw new Exception(
            "Falha na validacao do timeout.");
    }

    Console.WriteLine();
    Console.WriteLine("TESTE DE TIMEOUT APROVADO!");
}
finally
{
    await cliente.DropDatabaseAsync(nomeBanco);

    Console.WriteLine(
        "Banco temporario removido: " + nomeBanco);
}

public sealed class StoreFalso : INotificacaoConsumerStore
{
    public int Registros { get; private set; }

    public Task<bool> JaProcessadoAsync(
        Guid eventoId,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(false);
    }

    public Task<string?> ObterDestinatarioDaAnaliseConcluidaAsync(
        Guid analiseId,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<string?>("teste@example.com");
    }

    public Task RegistrarProcessamentoAsync(
        Guid eventoId,
        Guid analiseId,
        CancellationToken cancellationToken)
    {
        Registros++;
        return Task.CompletedTask;
    }
}

public sealed class EmailTimeoutFalso : IEmailNotificacaoSender
{
    public int Tentativas { get; private set; }

    public Task<string?> EnviarAsync(
        SolicitacaoEnvioEmail solicitacao,
        CancellationToken cancellationToken)
    {
        Tentativas++;

        throw new TimeoutException(
            "Resultado do envio desconhecido.");
    }
}
