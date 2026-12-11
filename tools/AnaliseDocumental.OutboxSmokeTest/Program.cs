using System.Text.Json;
using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.ValueObjects;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;
using MongoDB.Driver;

using AnaliseDocumentalEntity =
    AnaliseDocumental.Domain.Entities.AnaliseDocumental;

var mongoClient = new MongoClient(
    "mongodb://localhost:27017/?replicaSet=rs0");

var nomeBanco =
    "analise_documental_outbox_teste_" +
    Guid.NewGuid().ToString("N")[..8];

var database = mongoClient.GetDatabase(nomeBanco);

var repository = new AnaliseDocumentalRepository(database);

var conclusaoRepository = new ConclusaoComOutboxRepository(
    mongoClient,
    database);

Console.WriteLine($"Banco de teste: {nomeBanco}");

var analise = new AnaliseDocumentalEntity(
    "Joao da Silva",
    new Cpf("52998224725"),
    new Email("teste@example.com"),
    new ArquivoDocumento(
        "documento-ficticio.pdf",
        "testes/documento-ficticio.pdf",
        "application/pdf"));

analise.IniciarProcessamento();

analise.RegistrarResultadoOcr(
    "FICHA CADASTRAL FICTICIA - JOAO DA SILVA - CPF 52998224725",
    confiancaOcr: 95.5);

await repository.AdicionarAsync(analise);

Console.WriteLine("Analise ficticia criada no MongoDB.");

var antes = await repository.BuscarPorIdAsync(analise.Id);

if (antes?.Status != StatusProcessamento.Processando)
{
    throw new Exception(
        "A analise nao foi persistida como Processando.");
}

analise.ConcluirAnalise(
    new ResultadoAnalise(
        "Ficha Cadastral",
        true,
        true,
        "Dados ficticios compativeis.",
        "Teste automatizado da Outbox."));

Console.WriteLine("Executando transacao de conclusao + Outbox...");

await conclusaoRepository.SalvarConclusaoAsync(analise);

var depois = await repository.BuscarPorIdAsync(analise.Id);

if (depois?.Status != StatusProcessamento.Concluido)
{
    throw new Exception(
        "A analise nao foi concluida no MongoDB.");
}

if (depois.ResultadoAnalise is null)
{
    throw new Exception(
        "O resultado da analise nao foi persistido.");
}

var colecaoOutbox = database
    .GetCollection<OutboxNotificacaoDocument>(
        "outbox_notificacoes");

var eventos = await colecaoOutbox
    .Find(x => x.AnaliseId == analise.Id)
    .ToListAsync();

if (eventos.Count != 1)
{
    throw new Exception(
        $"Esperado 1 evento Outbox. Encontrados: {eventos.Count}");
}

var evento = eventos[0];

if (evento.DataPublicacaoUtc is not null ||
    evento.Tentativas != 0)
{
    throw new Exception(
        "O evento Outbox nao esta pendente.");
}

using var json = JsonDocument.Parse(evento.MensagemJson);

var analiseIdJson = json.RootElement
    .GetProperty("analiseId")
    .GetGuid();

if (analiseIdJson != analise.Id)
{
    throw new Exception(
        "O AnaliseId da mensagem nao corresponde a analise.");
}

Console.WriteLine();
Console.WriteLine("Analise concluida: OK");
Console.WriteLine("Resultado da IA persistido: OK");
Console.WriteLine("Evento Outbox criado: OK");
Console.WriteLine("Evento pendente de publicacao: OK");
Console.WriteLine("Mensagem JSON validada: OK");
Console.WriteLine($"AnaliseId: {analise.Id}");
Console.WriteLine($"EventoId: {evento.EventoId}");
Console.WriteLine();
Console.WriteLine("TESTE DE INTEGRACAO OUTBOX APROVADO!");

// ======================================================
// TESTE 2 - ROLLBACK DA TRANSACAO
// ======================================================

Console.WriteLine();
Console.WriteLine("==========================================");
Console.WriteLine("TESTE DE ROLLBACK DA OUTBOX");
Console.WriteLine("==========================================");

var nomeBancoRollback =
    "analise_documental_rollback_teste_" +
    Guid.NewGuid().ToString("N")[..8];

var bancoRollback = mongoClient.GetDatabase(
    nomeBancoRollback);

var repositoryRollback =
    new AnaliseDocumentalRepository(bancoRollback);

var conclusaoRollback =
    new ConclusaoComOutboxRepository(
        mongoClient,
        bancoRollback);

Console.WriteLine($"Banco de teste: {nomeBancoRollback}");

var analiseRollback = new AnaliseDocumentalEntity(
    "Maria de Teste",
    new Cpf("11144477735"),
    new Email("teste.rollback@example.com"),
    new ArquivoDocumento(
        "documento-ficticio.pdf",
        "testes/rollback/documento.pdf",
        "application/pdf"));

analiseRollback.IniciarProcessamento();

analiseRollback.RegistrarResultadoOcr(
    "FICHA CADASTRAL FICTICIA",
    confiancaOcr: 95.0);

await repositoryRollback.AdicionarAsync(
    analiseRollback);

var colecaoRollback = bancoRollback
    .GetCollection<OutboxNotificacaoDocument>(
        "outbox_notificacoes");

// Criar propositalmente uma chave que vai entrar
// em conflito durante a transacao.
var eventoExistente = new OutboxNotificacaoDocument
{
    Id = $"analise-concluida:{analiseRollback.Id:D}",
    EventoId = Guid.NewGuid(),
    AnaliseId = analiseRollback.Id,
    TipoEvento = "TesteConflito",
    MensagemJson = "{}",
    DataCriacaoUtc = DateTime.UtcNow,
    Tentativas = 0
};

await colecaoRollback.InsertOneAsync(
    eventoExistente);

Console.WriteLine("Conflito de chave preparado.");

analiseRollback.ConcluirAnalise(
    new ResultadoAnalise(
        "Ficha Cadastral",
        true,
        true,
        "Resultado ficticio.",
        "Teste de rollback."));

var conflitoDetectado = false;

try
{
    await conclusaoRollback.SalvarConclusaoAsync(
        analiseRollback);
}
catch (MongoException ex) when (
    ex.Message.Contains(
        "E11000",
        StringComparison.OrdinalIgnoreCase) ||
    ex.Message.Contains(
        "duplicate key",
        StringComparison.OrdinalIgnoreCase))
{
    conflitoDetectado = true;

    Console.WriteLine(
        "Erro de chave duplicada detectado como esperado.");
}

if (!conflitoDetectado)
{
    throw new Exception(
        "A transacao deveria ter falhado por chave duplicada.");
}

// Consultar novamente a analise no banco.
var analiseAposFalha =
    await repositoryRollback.BuscarPorIdAsync(
        analiseRollback.Id);

if (analiseAposFalha is null)
{
    throw new Exception(
        "A analise desapareceu apos o rollback.");
}

if (analiseAposFalha.Status !=
    StatusProcessamento.Processando)
{
    throw new Exception(
        "FALHA: a conclusao nao foi desfeita.");
}

if (analiseAposFalha.ResultadoAnalise is not null ||
    analiseAposFalha.DataAnaliseIa is not null)
{
    throw new Exception(
        "FALHA: dados da conclusao foram persistidos.");
}

var eventosAposFalha = await colecaoRollback
    .Find(x => x.AnaliseId == analiseRollback.Id)
    .ToListAsync();

if (eventosAposFalha.Count != 1 ||
    eventosAposFalha[0].EventoId != eventoExistente.EventoId)
{
    throw new Exception(
        "FALHA: estado da Outbox foi alterado.");
}

Console.WriteLine();
Console.WriteLine("Rollback executado: OK");
Console.WriteLine("Analise permanece Processando: OK");
Console.WriteLine("Resultado nao persistido: OK");
Console.WriteLine("Evento Outbox original preservado: OK");
Console.WriteLine();
Console.WriteLine("TESTE DE ROLLBACK OUTBOX APROVADO!");

// ======================================================
// TESTE 3 - PUBLICACAO REAL OUTBOX -> SQS
// ======================================================

Console.WriteLine();
Console.WriteLine("==========================================");
Console.WriteLine("TESTE DE PUBLICACAO OUTBOX -> SQS");
Console.WriteLine("==========================================");

const string endpointSqs = "http://127.0.0.1:9324";

const string filaSqs =
    "http://localhost:9324/000000000000/analise-documental-notificacoes";

var credenciaisSqs = new Amazon.Runtime.BasicAWSCredentials(
    "local",
    "local");

var configuracaoSqs = new Amazon.SQS.AmazonSQSConfig
{
    ServiceURL = endpointSqs,
    AuthenticationRegion = "us-east-1"
};

using var clienteSqsReal = new Amazon.SQS.AmazonSQSClient(
    credenciaisSqs,
    configuracaoSqs);

var repositorioOutboxSqs =
    new OutboxNotificacaoRepository(database);

var publisherSqs =
    new AnaliseDocumental.Infrastructure.Messaging.Sqs.SqsNotificacaoPublisher(
        clienteSqsReal,
        filaSqs);

var servicoOutboxSqs =
    new AnaliseDocumental.Application.Notificacoes.Services.OutboxPublisherService(
        repositorioOutboxSqs,
        publisherSqs);

// Este banco foi criado pelo primeiro teste de integracao.
// Possui exatamente um evento Outbox pendente.
var pendentesAntes = await colecaoOutbox.CountDocumentsAsync(
    x => x.DataPublicacaoUtc == null);

if (pendentesAntes != 1)
{
    throw new Exception(
        $"Esperado 1 evento pendente. Encontrados: {pendentesAntes}");
}

Console.WriteLine("Evento pendente encontrado.");
Console.WriteLine($"EventoId: {evento.EventoId}");

Console.WriteLine("Publicando notificacao no SQS...");

var publicado = await servicoOutboxSqs.ProcessarProximaAsync();

if (!publicado)
{
    var falha = await colecaoOutbox
        .Find(x => x.Id == evento.Id)
        .FirstOrDefaultAsync();

    throw new Exception(
        "Falha na publicacao SQS. UltimoErro: " +
        (falha?.UltimoErro ?? "Nao registrado"));
}

Console.WriteLine("OutboxPublisherService executado.");

// Verificar se o MongoDB confirmou a publicacao.
var eventoPublicado = await colecaoOutbox
    .Find(x => x.Id == evento.Id)
    .FirstOrDefaultAsync();

if (eventoPublicado is null)
{
    throw new Exception("Evento Outbox nao encontrado.");
}

if (eventoPublicado.DataPublicacaoUtc is null)
{
    throw new Exception(
        "A data de publicacao nao foi registrada.");
}

if (eventoPublicado.Tentativas != 1)
{
    throw new Exception(
        $"Numero inesperado de tentativas: {eventoPublicado.Tentativas}");
}

if (eventoPublicado.TokenReserva is not null ||
    eventoPublicado.ReservadoAteUtc is not null)
{
    throw new Exception(
        "A reserva nao foi liberada apos a publicacao.");
}

Console.WriteLine("Publicacao confirmada no MongoDB.");

// Verificar se o evento publicado nao volta a ser reservado.
var segundaPublicacao =
    await servicoOutboxSqs.ProcessarProximaAsync();

if (segundaPublicacao)
{
    throw new Exception(
        "Um evento ja publicado foi processado novamente.");
}

Console.WriteLine("Reprocessamento indevido bloqueado.");

// Consumir a mensagem diretamente do ElasticMQ para validar
// o transporte real e os identificadores.
var mensagemEncontrada = false;

for (var tentativaSqs = 1;
     tentativaSqs <= 5 && !mensagemEncontrada;
     tentativaSqs++)
{
    var respostaSqs = await clienteSqsReal.ReceiveMessageAsync(
        new Amazon.SQS.Model.ReceiveMessageRequest
        {
            QueueUrl = filaSqs,
            MaxNumberOfMessages = 10,
            WaitTimeSeconds = 2
        });

    foreach (var mensagemSqs in
        respostaSqs.Messages ?? new List<Amazon.SQS.Model.Message>())
    {
        using var jsonSqs = JsonDocument.Parse(
            mensagemSqs.Body);

        var eventoIdRecebido = jsonSqs.RootElement
            .GetProperty("eventoId")
            .GetGuid();

        if (eventoIdRecebido != evento.EventoId)
        {
            continue;
        }

        var analiseIdRecebido = jsonSqs.RootElement
            .GetProperty("analiseId")
            .GetGuid();

        if (analiseIdRecebido != analise.Id)
        {
            throw new Exception(
                "AnaliseId recebido no SQS nao corresponde ao original.");
        }

        Console.WriteLine("Mensagem encontrada no SQS.");
        Console.WriteLine($"MessageId: {mensagemSqs.MessageId}");

        await clienteSqsReal.DeleteMessageAsync(
            new Amazon.SQS.Model.DeleteMessageRequest
            {
                QueueUrl = filaSqs,
                ReceiptHandle = mensagemSqs.ReceiptHandle
            });

        mensagemEncontrada = true;
        break;
    }
}

if (!mensagemEncontrada)
{
    throw new Exception(
        "A mensagem publicada nao foi localizada no ElasticMQ.");
}

Console.WriteLine("Mensagem validada e removida da fila.");
Console.WriteLine();
Console.WriteLine("Publicacao no SQS: OK");
Console.WriteLine("Confirmacao no MongoDB: OK");
Console.WriteLine("Reserva liberada: OK");
Console.WriteLine("Reprocessamento indevido bloqueado: OK");
Console.WriteLine("Recebimento real no ElasticMQ: OK");
Console.WriteLine();
Console.WriteLine("TESTE DE PUBLICACAO OUTBOX SQS APROVADO!");
