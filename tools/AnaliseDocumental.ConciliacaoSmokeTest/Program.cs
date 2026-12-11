using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Conciliacao;
using AnaliseDocumental.Notificacoes.Consumer.Processamento;
using MongoDB.Bson;
using MongoDB.Driver;

var cliente = new MongoClient(
    "mongodb://localhost:27017/?replicaSet=rs0");

var nomeBanco = "ad_concil_smoke_" + Guid.NewGuid().ToString("N");
var banco = cliente.GetDatabase(nomeBanco);

var colecao = banco.GetCollection<BsonDocument>(
    "controle_envio_notificacoes_teste");

var store = new RegistroPendenciaConciliacaoMongoStore(banco);

try
{
    var eventoId = Guid.NewGuid();
    var analiseId = Guid.NewGuid();

    await colecao.InsertOneAsync(new BsonDocument
    {
        { "_id", eventoId.ToString("D") },
        { "AnaliseId", analiseId.ToString("D") },
        { "Estado", "EnvioIniciado" },
        { "ReservaExpiraEmUtc", DateTime.UtcNow.AddMinutes(-10) }
    });

    // Teste 1: registrar uma nova pendencia.
    var primeira = await store.RegistrarAsync(
        eventoId, analiseId, CancellationToken.None);

    if (!primeira)
        throw new Exception("Falha: pendencia nao foi criada.");

    var documento = await colecao
        .Find(Builders<BsonDocument>.Filter.Eq(
            "_id", eventoId.ToString("D")))
        .FirstOrDefaultAsync();

    if (documento is null ||
        documento["Estado"].AsString != "EnvioIniciado" ||
        documento["Conciliacao"]["Situacao"].AsString != "Pendente" ||
        documento["Conciliacao"]["Origem"].AsString != "ConsumerSqs")
    {
        throw new Exception("Falha: documento inconsistente.");
    }

    Console.WriteLine("OK 1: pendencia criada e estado preservado.");

    // Teste 2: repetir a operacao nao deve sobrescrever a pendencia.
    var segunda = await store.RegistrarAsync(
        eventoId, analiseId, CancellationToken.None);

    if (segunda)
        throw new Exception("Falha: registro duplicado.");

    Console.WriteLine("OK 2: registro idempotente.");

    // Teste 3: estado diferente de EnvioIniciado deve ser rejeitado.
    var outroEvento = Guid.NewGuid();

    await colecao.InsertOneAsync(new BsonDocument
    {
        { "_id", outroEvento.ToString("D") },
        { "AnaliseId", analiseId.ToString("D") },
        { "Estado", "Reservada" },
        { "ReservaExpiraEmUtc", DateTime.UtcNow.AddMinutes(-10) }
    });

    var rejeitou = false;

    try
    {
        await store.RegistrarAsync(
            outroEvento, analiseId, CancellationToken.None);
    }
    catch (InvalidOperationException)
    {
        rejeitou = true;
    }

    if (!rejeitou)
        throw new Exception("Falha: estado invalido foi aceito.");

    Console.WriteLine("OK 3: estado invalido rejeitado.");
    // Teste 4: registrar uma evidencia na conciliacao pendente.
    var evidenciaStore = new RegistroEvidenciaConciliacaoMongoStore(banco);
    var registroId = Guid.NewGuid();

    var evidenciaCriada = await evidenciaStore.RegistrarAsync(
        eventoId,
        analiseId,
        registroId,
        "Operador de teste",
        "Verificacao de envio realizada",
        "evidencia-teste-001",
        CancellationToken.None);

    if (!evidenciaCriada)
        throw new Exception("Falha: evidencia nao registrada.");

    var filtroEvento = Builders<BsonDocument>.Filter.Eq(
        "_id", eventoId.ToString("D"));

    var eventoAtualizado = await colecao
        .Find(filtroEvento)
        .FirstOrDefaultAsync();

    var historico = eventoAtualizado!["Conciliacao"]
        .AsBsonDocument["Historico"].AsBsonArray;

    if (historico.Count != 1 ||
        eventoAtualizado["Estado"].AsString != "EnvioIniciado" ||
        historico[0].AsBsonDocument["RegistroId"].AsString !=
            registroId.ToString("D"))
    {
        throw new Exception("Falha: historico inconsistente.");
    }

    Console.WriteLine("OK 4: evidencia registrada e estado preservado.");

    // Teste 5: repetir o RegistroId nao pode duplicar a evidencia.
    var duplicada = await evidenciaStore.RegistrarAsync(
        eventoId,
        analiseId,
        registroId,
        "Operador de teste",
        "Verificacao de envio realizada",
        "evidencia-teste-001",
        CancellationToken.None);

    if (duplicada)
        throw new Exception("Falha: evidencia duplicada.");

    eventoAtualizado = await colecao
        .Find(filtroEvento)
        .FirstOrDefaultAsync();

    historico = eventoAtualizado!["Conciliacao"]
        .AsBsonDocument["Historico"].AsBsonArray;

    if (historico.Count != 1)
        throw new Exception("Falha: historico duplicado.");

    Console.WriteLine("OK 5: duplicidade de evidencia bloqueada.");

    // Teste 6: nao registrar evidencia em estado invalido.
    var rejeitouEvidencia = false;

    try
    {
        await evidenciaStore.RegistrarAsync(
            outroEvento,
            analiseId,
            Guid.NewGuid(),
            "Operador de teste",
            "Tentativa em estado invalido",
            "evidencia-teste-002",
            CancellationToken.None);
    }
    catch (InvalidOperationException)
    {
        rejeitouEvidencia = true;
    }

    if (!rejeitouEvidencia)
        throw new Exception("Falha: evidencia aceita em estado invalido.");

    Console.WriteLine("OK 6: evidencia rejeitada em estado invalido.");

    // Teste 7: mesmo RegistroId com conteudo diferente deve falhar.
    var conflitoDetectado = false;

    try
    {
        await evidenciaStore.RegistrarAsync(
            eventoId,
            analiseId,
            registroId,
            "Operador de teste",
            "Descricao alterada indevidamente",
            "evidencia-teste-001",
            CancellationToken.None);
    }
    catch (InvalidOperationException ex)
        when (ex.Message.Contains("RegistroId ja utilizado"))
    {
        conflitoDetectado = true;
    }

    if (!conflitoDetectado)
        throw new Exception("Falha: conflito de evidencia nao detectado.");

    eventoAtualizado = await colecao
        .Find(filtroEvento)
        .FirstOrDefaultAsync();

    historico = eventoAtualizado!["Conciliacao"]
        .AsBsonDocument["Historico"].AsBsonArray;

    if (historico.Count != 1 ||
        historico[0].AsBsonDocument["Descricao"].AsString !=
            "Verificacao de envio realizada")
    {
        throw new Exception("Falha: evidencia original foi alterada.");
    }

    Console.WriteLine("OK 7: conflito detectado e evidencia original preservada.");

    // Teste 8: encerrar com evidencia existente.
    var encerramentoStore = new EncerramentoConciliacaoMongoStore(banco);
    var decisaoId = Guid.NewGuid();

    var encerrada = await encerramentoStore.EncerrarAsync(
        eventoId,
        analiseId,
        decisaoId,
        registroId,
        "Operador de teste",
        "ResultadoIndeterminado",
        "Nao foi possivel comprovar o envio.",
        CancellationToken.None);

    if (!encerrada)
        throw new Exception("Falha: conciliacao nao encerrada.");

    eventoAtualizado = await colecao
        .Find(filtroEvento)
        .FirstOrDefaultAsync();

    var conciliacao = eventoAtualizado!["Conciliacao"].AsBsonDocument;
    historico = conciliacao["Historico"].AsBsonArray;

    if (eventoAtualizado["Estado"].AsString != "EnvioIniciado" ||
        conciliacao["Situacao"].AsString != "Encerrada" ||
        conciliacao["Encerramento"]["Resultado"].AsString !=
            "ResultadoIndeterminado" ||
        historico.Count != 2)
    {
        throw new Exception(
            "Falha: encerramento ou historico inconsistente.");
    }

    Console.WriteLine("OK 8: conciliacao encerrada e historico preservado.");

    // Teste 9: repetir exatamente a mesma decisao.
    var encerramentoDuplicado = await encerramentoStore.EncerrarAsync(
        eventoId,
        analiseId,
        decisaoId,
        registroId,
        "Operador de teste",
        "ResultadoIndeterminado",
        "Nao foi possivel comprovar o envio.",
        CancellationToken.None);

    if (encerramentoDuplicado)
        throw new Exception("Falha: encerramento duplicado.");

    eventoAtualizado = await colecao
        .Find(filtroEvento)
        .FirstOrDefaultAsync();

    historico = eventoAtualizado!["Conciliacao"]
        .AsBsonDocument["Historico"].AsBsonArray;

    if (historico.Count != 2)
        throw new Exception("Falha: historico duplicado.");

    Console.WriteLine("OK 9: encerramento idempotente.");

    // Teste 10: mesmo DecisaoId com dados diferentes.
    var conflitoEncerramento = false;

    try
    {
        await encerramentoStore.EncerrarAsync(
            eventoId,
            analiseId,
            decisaoId,
            registroId,
            "Operador de teste",
            "EnvioComprovado",
            "Tentativa de alterar uma decisao anterior.",
            CancellationToken.None);
    }
    catch (InvalidOperationException ex)
        when (ex.Message.Contains("DecisaoId reutilizado"))
    {
        conflitoEncerramento = true;
    }

    if (!conflitoEncerramento)
        throw new Exception("Falha: conflito nao detectado.");

    Console.WriteLine("OK 10: decisao conflitante rejeitada.");

    // Teste 11: nao encerrar sem evidencia.
    var eventoSemEvidencia = Guid.NewGuid();

    await colecao.InsertOneAsync(new BsonDocument
    {
        { "_id", eventoSemEvidencia.ToString("D") },
        { "AnaliseId", analiseId.ToString("D") },
        { "Estado", "EnvioIniciado" },
        {
            "Conciliacao", new BsonDocument
            {
                { "Situacao", "Pendente" }
            }
        }
    });

    var ausenciaEvidenciaBloqueada = false;

    try
    {
        await encerramentoStore.EncerrarAsync(
            eventoSemEvidencia,
            analiseId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Operador de teste",
            "ResultadoIndeterminado",
            "Tentativa sem evidencia registrada.",
            CancellationToken.None);
    }
    catch (InvalidOperationException)
    {
        ausenciaEvidenciaBloqueada = true;
    }

    if (!ausenciaEvidenciaBloqueada)
        throw new Exception("Falha: encerramento sem evidencia.");

    Console.WriteLine("OK 11: encerramento sem evidencia bloqueado.");

    // Teste 12: uma conciliacao encerrada nao pode ser reaberta
    // automaticamente por uma nova tentativa de registro.
    var registroAposEncerramento = await store.RegistrarAsync(
        eventoId,
        analiseId,
        CancellationToken.None);

    if (registroAposEncerramento)
    {
        throw new Exception(
            "Falha: conciliacao encerrada foi registrada novamente.");
    }

    eventoAtualizado = await colecao
        .Find(filtroEvento)
        .FirstOrDefaultAsync();

    conciliacao = eventoAtualizado!["Conciliacao"].AsBsonDocument;
    historico = conciliacao["Historico"].AsBsonArray;

    if (eventoAtualizado["Estado"].AsString != "EnvioIniciado" ||
        conciliacao["Situacao"].AsString != "Encerrada" ||
        historico.Count != 2 ||
        conciliacao["Encerramento"]["DecisaoId"].AsString !=
            decisaoId.ToString("D"))
    {
        throw new Exception(
            "Falha: encerramento ou historico foi modificado.");
    }

    Console.WriteLine("OK 12: conciliacao encerrada preservada.");

    // Teste 13: duas decisoes concorrentes para o mesmo evento.
    var eventoConcorrente = Guid.NewGuid();
    var evidenciaConcorrente = Guid.NewGuid();

    await colecao.InsertOneAsync(new BsonDocument
    {
        { "_id", eventoConcorrente.ToString("D") },
        { "AnaliseId", analiseId.ToString("D") },
        { "Estado", "EnvioIniciado" },
        {
            "Conciliacao", new BsonDocument
            {
                { "Situacao", "Pendente" },
                { "Historico", new BsonArray() }
            }
        }
    });

    await evidenciaStore.RegistrarAsync(
        eventoConcorrente,
        analiseId,
        evidenciaConcorrente,
        "Operador de teste",
        "Evidencia para teste de concorrencia",
        "evidencia-concorrencia-001",
        CancellationToken.None);

    async Task<string> TentarEncerrarConcorrenteAsync(
        Guid decisao,
        string justificativa)
    {
        try
        {
            var sucesso = await encerramentoStore.EncerrarAsync(
                eventoConcorrente,
                analiseId,
                decisao,
                evidenciaConcorrente,
                "Operador de teste",
                "ResultadoIndeterminado",
                justificativa,
                CancellationToken.None);

            return sucesso ? "Aceita" : "Duplicada";
        }
        catch (InvalidOperationException)
        {
            return "Conflito";
        }
    }

    var resultadosConcorrentes = await Task.WhenAll(
        TentarEncerrarConcorrenteAsync(
            Guid.NewGuid(), "Decisao concorrente A."),
        TentarEncerrarConcorrenteAsync(
            Guid.NewGuid(), "Decisao concorrente B."));

    var documentoConcorrente = await colecao
        .Find(Builders<BsonDocument>.Filter.Eq(
            "_id", eventoConcorrente.ToString("D")))
        .FirstOrDefaultAsync();

    var conciliacaoConcorrente = documentoConcorrente!["Conciliacao"]
        .AsBsonDocument;

    var historicoConcorrente = conciliacaoConcorrente["Historico"]
        .AsBsonArray;

    if (resultadosConcorrentes.Count(x => x == "Aceita") != 1 ||
        resultadosConcorrentes.Count(x => x == "Conflito") != 1 ||
        conciliacaoConcorrente["Situacao"].AsString != "Encerrada" ||
        documentoConcorrente["Estado"].AsString != "EnvioIniciado" ||
        historicoConcorrente.Count != 2)
    {
        throw new Exception(
            "Falha: encerramentos concorrentes inconsistentes.");
    }

    Console.WriteLine("OK 13: encerramento concorrente protegido.");

    Console.WriteLine("TESTES DE CONCILIACAO: APROVADOS");
}
finally
{
    await cliente.DropDatabaseAsync(nomeBanco);
    Console.WriteLine("Banco temporario removido.");
}
