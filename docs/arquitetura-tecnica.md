# Analise Documental — Arquitetura Tecnica

## 1. Objetivo

Sistema de processamento assíncrono de documentos,
com armazenamento, análise automatizada e notificações.

O projeto utiliza uma arquitetura desacoplada,
orientada a eventos e com persistência dos estados
de processamento.

## 2. Tecnologias

| Componente | Tecnologia |
|---|---|
| Backend | .NET 10 / C# |
| API | ASP.NET Core |
| Persistência | MongoDB |
| Arquivos | S3 / MinIO local |
| Mensageria documental | Apache Kafka |
| OCR | PaddleOCR |
| Análise com IA | Ollama |
| Mensageria de notificações | Amazon SQS / ElasticMQ local |
| E-mail | Amazon SES / simulador local |
| Testes | xUnit, Moq e testes de integração |

## 3. Fluxo de processamento documental

1. Cliente envia documento e dados pela API.
2. API armazena o arquivo no storage.
3. Metadados e estado são persistidos no MongoDB.
4. Evento é publicado no Kafka.
5. Worker consome o evento.
6. Documento é processado pelo OCR.
7. Dados extraídos são analisados com IA local.
8. Resultado e estado são persistidos.

O processamento assíncrono desacopla o recebimento
do documento da execução das etapas de análise.

## 4. Fluxo de notificações

1. Conclusão da análise gera uma notificação.
2. Outbox registra a necessidade de publicação.
3. Publicador encaminha mensagem ao SQS.
4. Consumer recebe a mensagem.
5. Controle MongoDB verifica duplicidade e reserva.
6. Estado é alterado para EnvioIniciado.
7. Provedor de e-mail é acionado.
8. Havendo confirmação, o estado passa a Concluida.
9. Mensagem SQS é removida após processamento bem-sucedido.

O Amazon SES está implementado como adaptador,
mas a integração real ainda não foi validada.

## 5. Idempotência e prevenção de duplicidade

A identificação do evento é utilizada no
controle persistente de envio.

Estados principais:

- Reservada
- EnvioIniciado
- Concluida

Reservas expiradas antes do início do envio
podem ser retomadas conforme as regras do controle.

Após o início do envio, uma resposta incerta
não autoriza reenvio automático.

Um timeout pode ocorrer depois de o provedor
ter aceitado a solicitação.

Nessa situação, o evento deve ser encaminhado
para conciliação operacional.

## 6. Conciliação administrativa

Operações implementadas:

- Listar conciliações pendentes.
- Registrar evidências.
- Encerrar investigação com decisão auditável.

Os endpoints administrativos exigem autenticação
JWT e permissão de gerenciamento.

A autenticação JWT implementada é destinada
ao desenvolvimento local.

As decisões são registradas com:

- Identificador da decisão.
- Evidência relacionada.
- Responsável.
- Justificativa.
- Data UTC.

O encerramento administrativo não confirma
automaticamente a entrega do e-mail.

## 7. Amazon SES e IAM

Existem duas implementações de envio:

- EmailNotificacaoSimuladoSender
- EmailNotificacaoSesSender

O simulador permanece como provedor padrão.

O envio real exige configuração explícita.

O identificador retornado pelo SES (MessageId)
é encaminhado ao controle de envio e pode ser
persistido em IdentificadorProvedor.

MessageId indica aceitação da solicitação pelo SES,
não entrega à caixa postal.

Existe um modelo de política IAM de menor privilégio
em docs/aws/iam-ses-envio.template.json.

A política ainda não foi aplicada em uma conta AWS.

## 8. DLQ

O ElasticMQ local possui uma fila principal de testes
e uma Dead Letter Queue.

A política de redirecionamento foi verificada com:

maxReceiveCount = 3

A investigação das mensagens encontradas está em:

docs/operacao/investigacao-dlq.md

Mensagens com resultado de envio incerto não devem
ser reenviadas automaticamente.

## 9. Observabilidade

Os logs estruturados utilizam escopos com:

- SqsMessageId
- EventoId
- AnaliseId

Os escopos foram validados em testes locais,
inclusive durante o tratamento de exceções.

Não devem ser registrados em logs:

- CPF
- Endereço de e-mail do destinatário
- Conteúdo integral de documentos
- Credenciais ou tokens

## 10. Testes

Última suíte completa validada:

- 84 testes automatizados aprovados.
- Nenhuma falha.

Também foram executados testes de integração
isolados com MongoDB para validar:

- Persistência do identificador do provedor.
- Preservação do estado após timeout.
- Bloqueio de reenvios.
- Necessidade de conciliação.

Esses testes não utilizaram envio real pelo SES.

## 11. Limitações e próximos trabalhos

- Validar integração real com Amazon SES.
- Configurar identidades e permissões IAM reais.
- Revisar autenticação para ambientes não locais.
- Validar observabilidade em ambiente AWS.
- Definir alertas e retenção operacional da DLQ.
- Revisar configuração de infraestrutura e segurança.
- Preparar documentação de execução e implantação.

Este documento descreve a implementação local
verificada até 11/12/2026, não uma implantação
em produção.
