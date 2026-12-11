# Investigacao operacional da DLQ

## Ambiente

- Data da investigacao: 2026-12-11
- Provedor: ElasticMQ local
- Fila principal: analise-documental-notificacoes-consumo-teste
- DLQ: analise-documental-notificacoes-consumo-teste-dlq
- maxReceiveCount: 3

## Ocorrencia 1 - Envio com resultado incerto

SqsMessageId:
1a0d41fc-3a99-4823-8707-8ff3cd709678

EventoId:
81724080-ba30-4827-ac0d-148d756fdb21

AnaliseId:
f1deb571-bd0c-4ac9-adb2-9ad537a51c8d

Evidencias no MongoDB:

- Estado: EnvioIniciado
- Conciliacao: Pendente
- Origem: TesteManual
- ConfirmadoEmUtc: ausente
- IdentificadorProvedor: ausente

Diagnostico:

O resultado do envio permanece desconhecido.

Nao existe comprovacao suficiente para afirmar
que o provedor aceitou ou rejeitou a notificacao.

Acao:

Manter o evento sob conciliacao.
Nao reenviar automaticamente.

## Ocorrencia 2 - Mensagem nao interpretavel

SqsMessageId:
fa742f23-b98e-4249-a4ba-182aba0f78e6

Evidencias:

- Conteudo nao interpretavel como JSON.
- EventoId nao identificado.
- AnaliseId nao identificado.
- Conteudo diferente de TESTE_DLQ_INVALIDO.
- Origem da publicacao nao identificada.

Diagnostico:

Mensagem incompatível com o formato esperado
pelo Consumer.

Acao:

Preservar a mensagem para investigacao.
Nao atribuir sua origem a testes sem evidencia.
Nao realizar reenvio automatico.

## Procedimento operacional

1. Consultar a quantidade de mensagens na DLQ.
2. Correlacionar identificadores com logs e MongoDB.
3. Verificar o estado do envio antes de qualquer acao.
4. Preservar mensagens com resultado de envio incerto.
5. Registrar o diagnostico e a decisao do responsavel.
6. Somente excluir ou reprocessar apos analise e autorizacao.

## Cuidados

ReceiveMessage incrementa o contador de recebimentos,
inclusive quando VisibilityTimeout = 0.

Para monitorar quantidades, preferir
GetQueueAttributes.

Nao registrar CPF, email, conteudo documental,
credenciais ou corpo integral de mensagens nos logs.

A existencia de MessageId do Amazon SES confirma
aceitacao da solicitacao, nao entrega ao destinatario.

## Pendencias

- Identificar a origem da segunda mensagem.
- Definir politica de retencao operacional.
- Definir alertas para acumulacao na DLQ.
- Validar observabilidade no ambiente AWS real.
