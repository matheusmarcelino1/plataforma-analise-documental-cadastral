using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using MongoDB.Bson;
using MongoDB.Driver;

var client = new MongoClient(
    "mongodb://localhost:27017/?replicaSet=rs0");

var nomeBanco = "ad_reserva_smoke_" +
    Guid.NewGuid().ToString("N");

var database = client.GetDatabase(nomeBanco);

var store = new ControleEnvioNotificacaoMongoStore(database);

var cancellationToken = CancellationToken.None;

static void Verificar(bool condicao, string descricao)
{
    if (!condicao)
        throw new Exception("FALHOU: " + descricao);

    Console.WriteLine("OK: " + descricao);
}

Console.WriteLine("Iniciando testes de reserva atomica...");

try
{
    // TESTE 1: Concorrencia entre 10 tentativas.
    var eventoId = Guid.NewGuid();
    var analiseId = Guid.NewGuid();

    var tentativas = await Task.WhenAll(
        Enumerable.Range(0, 10).Select(
            _ => store.TentarReservarAsync(
                eventoId,
                analiseId,
                cancellationToken)));

    var reservadas = tentativas
        .Where(x => x.Situacao == SituacaoReservaEnvio.Reservada)
        .ToArray();

    Verificar(
        reservadas.Length == 1,
        "Somente um Consumer obteve a reserva");

    Verificar(
        tentativas.Count(x =>
            x.Situacao == SituacaoReservaEnvio.EmProcessamento) == 9,
        "Nove Consumers foram bloqueados");

    var token = reservadas.Single().TokenReserva!.Value;

    // TESTE 2: Marcar o inicio do envio.
    await store.MarcarInicioEnvioAsync(
        eventoId,
        token,
        cancellationToken);

    var duranteEnvio = await store.TentarReservarAsync(
        eventoId,
        analiseId,
        cancellationToken);

    Verificar(
        duranteEnvio.Situacao ==
            SituacaoReservaEnvio.EmProcessamento,
        "Evento em envio nao pode ser reservado novamente");

    // TESTE 3: Envio iniciado com reserva expirada.
    var colecao = database.GetCollection<BsonDocument>(
        "controle_envio_notificacoes_teste");

    await colecao.UpdateOneAsync(
        Builders<BsonDocument>.Filter.Eq(
            "_id", eventoId.ToString("D")),
        Builders<BsonDocument>.Update.Set(
            "ReservaExpiraEmUtc",
            DateTime.UtcNow.AddMinutes(-1)));

    var expirado = await store.TentarReservarAsync(
        eventoId,
        analiseId,
        cancellationToken);

    Verificar(
        expirado.Situacao ==
            SituacaoReservaEnvio.RequerConciliacao,
        "Envio iniciado e expirado exige conciliacao");

    // TESTE 4: Confirmacao do envio.
    await store.ConfirmarEnvioAsync(
        eventoId,
        token,
        "provedor-simulado-123",
        cancellationToken);

    var concluido = await store.TentarReservarAsync(
        eventoId,
        analiseId,
        cancellationToken);

    Verificar(
        concluido.Situacao ==
            SituacaoReservaEnvio.JaConcluida,
        "Envio confirmado nao pode ser repetido");

    // TESTE 5: Liberacao antes do envio.
    var segundoEvento = Guid.NewGuid();

    var primeiraReserva = await store.TentarReservarAsync(
        segundoEvento,
        analiseId,
        cancellationToken);

    await store.LiberarReservaAntesDoEnvioAsync(
        segundoEvento,
        primeiraReserva.TokenReserva!.Value,
        cancellationToken);

    var novaReserva = await store.TentarReservarAsync(
        segundoEvento,
        analiseId,
        cancellationToken);

    Verificar(
        novaReserva.Situacao ==
            SituacaoReservaEnvio.Reservada,
        "Reserva liberada pode ser adquirida novamente");

    Console.WriteLine();
    Console.WriteLine("TODOS OS TESTES DE RESERVA PASSARAM!");
}
finally
{
    // Remove exclusivamente o banco temporario deste teste.
    await client.DropDatabaseAsync(nomeBanco);
}
