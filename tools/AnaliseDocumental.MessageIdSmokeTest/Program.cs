using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using MongoDB.Bson;
using MongoDB.Driver;

var nomeBanco =
    "ad_messageid_smoke_" +
    Guid.NewGuid().ToString("N");

var cliente = new MongoClient(
    "mongodb://localhost:27017/?replicaSet=rs0");

var banco = cliente.GetDatabase(nomeBanco);

var controle = new ControleEnvioNotificacaoMongoStore(banco);

var eventoId = Guid.NewGuid();
var analiseId = Guid.NewGuid();

const string messageId = "ses-teste-123";

try
{
    Console.WriteLine("1. Criando reserva...");

    var reserva = await controle.TentarReservarAsync(
        eventoId,
        analiseId,
        CancellationToken.None);

    if (reserva.Situacao != SituacaoReservaEnvio.Reservada ||
        reserva.TokenReserva is not Guid token)
    {
        throw new Exception("Falha ao criar reserva.");
    }

    Console.WriteLine("2. Marcando inicio do envio...");

    await controle.MarcarInicioEnvioAsync(
        eventoId,
        token,
        CancellationToken.None);

    Console.WriteLine("3. Confirmando envio ficticio...");

    await controle.ConfirmarEnvioAsync(
        eventoId,
        token,
        messageId,
        CancellationToken.None);

    Console.WriteLine("4. Consultando MongoDB...");

    var colecao = banco.GetCollection<BsonDocument>(
        "controle_envio_notificacoes_teste");

    var documento = await colecao
        .Find(x => x["_id"] == eventoId.ToString("D"))
        .FirstOrDefaultAsync();

    if (documento is null)
    {
        throw new Exception("Documento nao encontrado.");
    }

    var estadoCorreto =
        documento["Estado"].AsString == "Concluida";

    var messageIdCorreto =
        documento.TryGetValue("IdentificadorProvedor", out var valor) &&
        valor.IsString &&
        valor.AsString == messageId;

    var reservaRemovida =
        !documento.Contains("ReservaExpiraEmUtc");

    Console.WriteLine();
    Console.WriteLine("===== RESULTADO =====");
    Console.WriteLine($"Estado concluido: {estadoCorreto}");
    Console.WriteLine($"MessageId persistido: {messageIdCorreto}");
    Console.WriteLine($"Reserva removida: {reservaRemovida}");

    if (!estadoCorreto ||
        !messageIdCorreto ||
        !reservaRemovida)
    {
        throw new Exception("Falha na validacao do MongoDB.");
    }

    Console.WriteLine();
    Console.WriteLine("TESTE DE INTEGRACAO APROVADO!");
}
finally
{
    await cliente.DropDatabaseAsync(nomeBanco);

    Console.WriteLine(
        "Banco temporario removido: " + nomeBanco);
}
