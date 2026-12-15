# Arquitetura — Análise Documental

**Referência:** commit `5191a3c`, homologações locais de 15/12/2026.

## 1. Diagrama de componentes e dados

```mermaid
flowchart TD
  U[Cliente HTTP com Bearer JWT] -->|multipart: cadastro + arquivo| A[API Cadastro ASP.NET Core]
  A -->|Dados cadastrais| M[(MongoDB)]
  A -->|Documento| S[Storage S3 compatível: MinIO local]
  A -->|DocumentoRecebido| K[(Kafka)]
  K -->|Consumo assíncrono| W[Worker de análise documental]
  W -->|Download| S
  W -->|Imagem/PDF| O[PaddleOCR FastAPI]
  O -->|Texto extraído| I[Ollama llama3:8b]
  I -->|Comparações e inconsistências| W
  W -->|Resultado/estado| M
  W -->|Conclusão + Outbox| M
  M -->|Outbox pendente| P[Worker publicador de notificações]
  P -->|Publica mensagem| Q[(SQS compatível: ElasticMQ local)]
  Q -->|Consome| C[Consumer de notificações]
  C -->|Envio| E[E-mail simulado no E2E]
  C -->|Reserva, confirmação, processamento| M
  C -->|ACK somente após processamento| Q
  W -.->|Falhas após retry| D[(Kafka DLQ)]
```

O fluxo assíncrono acima representa o **ambiente local homologado**. A integração com **AWS real** (S3, SQS, SES e IAM) não foi homologada.

## 2. Limites de responsabilidade

| Responsável | Entrada | Responsabilidade | Saída |
|---|---|---|---|
| API | Multipart de cadastro/arquivo | Validação de dados e persistência inicial; publicação de evento | HTTP 201 + evento Kafka |
| Kafka | Evento de documento recebido | Transporte e desacoplamento | Entrega ao Worker |
| Worker | Evento + documento | OCR, IA, comparação de CPF/nome, tratamento de erros | Resultado no MongoDB, Outbox de conclusão ou DLQ |
| OCR | Arquivo | Extração de texto e confiança | Texto/confiabilidade ou erro, inclusive caso sem texto |
| IA | Texto extraído | Interpretação do documento/inconsistências | Dados de análise para persistência |
| Outbox e publicador | Notificação persistida | Publicação desacoplada para SQS | Mensagem na fila + estado de publicação |
| Consumer | Mensagem SQS | Verificar idempotência, reservar, enviar, confirmar e ACK | Estado de notificação e mensagem removida |

### Camadas .NET

- **Domain:** regras e entidades centrais; sem dependência do transporte.
- **Application:** casos de uso, comandos/consultas e contratos.
- **Infrastructure:** MongoDB, storage e integrações técnicas.
- **Api / Worker / Notificacoes.Worker / Notificacoes.Consumer:** executáveis independentes que coordenam casos de uso.

A separação por camadas dá suporte a CQRS e à arquitetura orientada a eventos. Não afirmar isolamento de banco de dados por microsserviço sem verificação adicional: o ambiente local utiliza MongoDB compartilhado em bancos/coleções conforme a configuração do teste.

## 3. Consistência, idempotência e fluxo de notificações

A Outbox diminui a janela de inconsistência entre a conclusão de negócio e a publicação assíncrona de uma notificação. No fluxo do Consumer, a reserva e o estado de envio evitam reenvio automático em cenários incertos.

**Sequência conceitual do Consumer:**

1. Recebe evento de notificação da fila.
2. Consulta registros de processamento/reserva associados ao `EventoId`.
3. Quando permitido, reserva e marca início do envio.
4. Solicita e-mail (simulado no E2E).
5. Confirma envio no MongoDB e registra processamento.
6. Confirma a mensagem na fila apenas após um resultado admitido pela lógica de negócio.

**Cancelamento tardio:** há uma barreira explícita de `CancellationToken.ThrowIfCancellationRequested()` após `EnviarAsync` e antes de confirmar o MongoDB. Se um sender ignorar um cancelamento e retornar tardiamente, a aplicação não deve confirmar nem reencaminhar automaticamente: o estado `EnvioIniciado` permanece sujeito à conciliação.

**Renovação da visibilidade SQS:** implementação testada com opt-in **restrito ao E2E local** (atraso artificial de 40 segundos, renovação a cada 15 segundos com visibilidade de 30 segundos e máximo de 16 renovações). Não é uma política de heartbeat genérica homologada para produção.

**Garantia observada:** nos E2Es, houve uma confirmação por evento e fila vazia. Isso não equivale a uma promessa universal de *exactly-once delivery* em qualquer falha de rede/provedor.

## 4. Estados e tratamento de falhas

| Situação | Resultado observado ou proteção |
|---|---|
| Cadastro aceito | HTTP 201; análise persistida; evento Kafka publicado. |
| OCR + IA concluídos | Status `3` (Concluido no contexto do projeto), resultado no MongoDB e Outbox. |
| Sem texto identificável no documento | Serviço OCR gera erro; Worker faz retry, status `4` e DLQ; não produz Outbox de conclusão. |
| Falha de renovação da visibilidade E2E | Processor cancelado, sem ACK; envio potencialmente incerto exige conciliação. |
| Sender ignora cancelamento | Barreira pós-envio evita confirmação tardia. |
| Redelivery da mesma mensagem | Reserva/registro de processamento impedem reenvio automático observado nos cenários exercitados. |
| Resultado de envio indeterminado | Bloquear reenvio automático e permitir conciliação rastreável. |

Os estados numéricos indicados foram observados nas execuções informadas; não substituem os enums/contratos do código atual.

## 5. Segurança e isolamento E2E

A política `PoliticaExecucaoConsumerE2e` limita os testes automatizados à combinação de:

- Ambiente Development e autorização E2E explícita.
- MongoDB com conexão local exata e banco `analise_documental_e2e_<12hex>`.
- Endpoint ElasticMQ local e fila vinculada ao mesmo identificador do banco.
- Provedor `Simulado`; envio de e-mail real desabilitado.
- Prefixos de fila autorizados: `ad-e2e-notificacoes-...` e `ad-e2e-regras-notificacoes-...` com sufixo hexadecimal de 8 caracteres.

O `EmailNotificacaoSimuladoAtrasoE2eSender` tem política adicional mais estrita e aceita o prefixo original para o cenário de atraso. O segundo prefixo de fila foi exercitado com o sender simulado normal. Não generalizar essas exceções para AWS real.

## 6. Observabilidade e evidências

Para investigação, correlacione `AnaliseId`, `EventoId`, banco, tópico, grupo Consumer, bucket, fila e os arquivos de contexto do E2E. Verifique separadamente:

- Resultado da API; evento Kafka e lag do grupo.
- Status da análise e dados de OCR/IA persistidos.
- Quantidade de Outbox e `DataPublicacaoUtc`.
- Estados da reserva, confirmação e processamento de notificação no MongoDB.
- Mensagens visíveis/invisíveis no SQS local; confirmação e DLQ.

**Não colocar dados pessoais reais nos logs de demonstração ou relatórios.** As evidências de 15/12/2026 usaram documentos e endereços fictícios.

## 7. Limites arquiteturais ainda não homologados

| Dimensão | Situação |
|---|---|
| AWS S3 real | Não validado; MinIO local foi utilizado. |
| AWS SQS real | Não validado; ElasticMQ local foi utilizado. |
| AWS SES real | Não validado; e-mail simulado foi utilizado. |
| IAM/Policies reais | Não avaliados em uma conta AWS autorizada. |
| Segurança operacional em produção | Fora do escopo da homologação local. |
| Testes de carga/latência e SLO | Não medidos. |
| Precisão estatística do OCR/IA | Não medida; apenas cenários funcionais fictícios exercitados. |
| Documento sem texto com `DocumentoLegivel=false` | Não demonstrado; o fluxo observado encaminha erro à DLQ. |
