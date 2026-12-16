# Análise Documental — Plataforma de Validação Cadastral com IA

**Status:** homologação funcional **local** aprovada (15/12/2026). Integrações em serviços **AWS reais não homologadas**.

Este projeto demonstra o processamento assíncrono de documentos cadastrais com **ASP.NET Core / .NET 10**, **MongoDB**, **Kafka**, **PaddleOCR** e **Ollama**, seguido da publicação e do processamento de notificações com APIs compatíveis com **S3** e **SQS** em ambiente local.

A implementação está alinhada à frente de projeto paralelo do documento **Plano de Evolução Técnica e Profissional — Estagiário Backend**. O documento também contém metas profissionais e de certificação que não são verificáveis por testes de software.

## 1. Visão funcional

1. A API recebe nome, CPF, e-mail e documento via `POST /api/analises-documentais` (`multipart/form-data`).
2. O arquivo é armazenado por uma interface compatível com S3 (MinIO no E2E local), e os metadados/cadastro são persistidos no MongoDB.
3. A API produz evento no Kafka.
4. O Worker consome o evento, recupera o documento, executa OCR e análise de IA e persiste o resultado.
5. A conclusão produz uma notificação persistida em **Outbox**; o publicador envia a mensagem a uma fila compatível com SQS (ElasticMQ no E2E local).
6. O Consumer trata a mensagem, controla reservas e idempotência, registra o envio simulado e confirma a mensagem na fila.
7. Erros de OCR após retentativas podem ser encaminhados à **DLQ do Kafka**.

> **Importante:** sucesso com MinIO, ElasticMQ e e-mail simulado não comprova funcionamento de AWS S3, SQS, SES ou IAM em uma conta real.

Veja o detalhamento em [docs/ARQUITETURA.md](docs/ARQUITETURA.md) e as evidências em [docs/HOMOLOGACAO.md](docs/HOMOLOGACAO.md).

## 2. Componentes

| Projeto/serviço | Papel |
|---|---|
| `src/AnaliseDocumental.Api` | Receber e validar o cadastro/upload; persistir e publicar evento. |
| `src/AnaliseDocumental.Domain` | Modelo de domínio e regras centrais. |
| `src/AnaliseDocumental.Application` | Casos de uso e contratos de aplicação (incluindo separação de comandos/consultas). |
| `src/AnaliseDocumental.Infrastructure` | Persistência e adaptadores de infraestrutura. |
| `src/AnaliseDocumental.Worker` | Consumo Kafka, OCR, IA, persistência do resultado. |
| `src/AnaliseDocumental.Notificacoes.Worker` | Publicação de registros Outbox para SQS. |
| `src/AnaliseDocumental.Notificacoes.Consumer` | Consumo SQS, registro e confirmação de notificações. |
| `services/ocr/app.py` | Serviço FastAPI/PaddleOCR. |
| `tests/` | Testes unitários e smoke tests existentes. |

## 3. Pré-requisitos para demonstração local

- Windows e PowerShell; SDK **.NET 10 compatível** (um SDK .NET 11 também compilou os projetos `net10.0` na homologação).
- Docker Desktop/Engine e Compose.
- Python e as dependências do serviço OCR já configuradas; na homologação foi utilizada a `.venv` em `services/ocr`.
- Ollama com o modelo `llama3:8b` disponível localmente.
- Acesso autorizado ao código e às configurações de desenvolvimento.

### Endpoints observados na homologação

| Serviço | Endereço local |
|---|---|
| API (perfil local usual) | `http://localhost:5195` |
| MongoDB | `127.0.0.1:27017` |
| Kafka | `127.0.0.1:9092` |
| MinIO S3 | `http://127.0.0.1:9000` |
| OCR FastAPI | `http://127.0.0.1:8001` |
| Ollama | `http://127.0.0.1:11434` |
| ElasticMQ SQS | `http://127.0.0.1:9324` |

A porta da API é configurável; o teste de homologação iniciou uma API isolada em porta dinâmica. **Não suponha que o `compose.yaml` sozinho suba todos os componentes**: o ambiente de homologação utilizou componentes locais adicionais e/ou um Compose complementar. Revise os arquivos Compose efetivos do seu checkout antes de iniciar serviços.

## 4. Preparação e verificação do ambiente

Execute no PowerShell a partir de `C:\Projetos\AnaliseDocumental-Publicacao` (ajuste o caminho se o clone estiver em outro local):

```powershell
$repo = 'C:\Projetos\AnaliseDocumental-Publicacao'
Set-Location $repo

git status --short
dotnet --info
docker ps --format '{{.Names}}'

# Verificação dos endpoints sem publicar mensagens
Test-NetConnection 127.0.0.1 -Port 27017
Test-NetConnection 127.0.0.1 -Port 9092
Test-NetConnection 127.0.0.1 -Port 9000
Test-NetConnection 127.0.0.1 -Port 9324
Invoke-RestMethod http://127.0.0.1:11434/api/tags
```

Para o OCR, em um **terminal separado**, e apenas se não estiver rodando, use o ambiente virtual existente:

```powershell
Set-Location 'C:\Projetos\AnaliseDocumental-Publicacao\services\ocr'
.\.venv\Scripts\python.exe -m uvicorn app:app --host 127.0.0.1 --port 8001
```

Verificação em outro terminal:

```powershell
Invoke-RestMethod http://127.0.0.1:8001/health
```

O endpoint `/health` e a inicialização acima são compatíveis com a implementação `services/ocr/app.py` revisada na fonte anterior; confirme seu checkout atual caso o serviço tenha sido modificado.

## 5. Configuração sem segredos no repositório

Antes de iniciar a API/Workers, confira as configurações efetivas do checkout. Os seguintes grupos e nomes de chave foram observados no código e nos E2Es:

| Componente | Grupos típicos de configuração |
|---|---|
| API | `MongoDb`, `Storage`, `Kafka`, autenticação JWT |
| Worker documental | `MongoDb`, `S3`, `Kafka`, `PaddleOcr`, `Ollama` |
| Publicador Outbox | `MongoDb`, `Sqs` |
| Consumer | `MongoDb`, `Sqs`, `Notificacoes:Consumer`, `Notificacoes:Email` |

Para sobrepor configurações hierárquicas com variáveis de ambiente no .NET, use `__`, por exemplo `MongoDb__DatabaseName` e `PaddleOcr__BaseUrl`. **Não copie credenciais ou chaves reais para README, logs públicos ou Git.** Utilize mecanismos locais seguros de configuração e secrets para cada ambiente.

O Consumer E2E exige uma política restritiva: ambiente Development, endpoints de MongoDB e SQS locais e provedor de e-mail `Simulado`. Flags para envio real não devem ser habilitadas ao reproduzir os cenários locais. O atraso artificial e a renovação de visibilidade SQS estão protegidos por opt-in específico de teste E2E, não são funcionalidades de produção homologadas.

## 6. Compilação e testes

```powershell
$repo = 'C:\Projetos\AnaliseDocumental-Publicacao'
Set-Location $repo

dotnet build .\src\AnaliseDocumental.Api\AnaliseDocumental.Api.csproj -c Release
dotnet build .\src\AnaliseDocumental.Worker\AnaliseDocumental.Worker.csproj -c Release
dotnet build .\src\AnaliseDocumental.Notificacoes.Worker\AnaliseDocumental.Notificacoes.Worker.csproj -c Release
dotnet build .\src\AnaliseDocumental.Notificacoes.Consumer\AnaliseDocumental.Notificacoes.Consumer.csproj -c Release

foreach ($p in @(
  'AnaliseDocumental.Domain.Tests',
  'AnaliseDocumental.Application.Tests',
  'AnaliseDocumental.Infrastructure.Tests',
  'AnaliseDocumental.Notificacoes.Consumer.Tests'
)) {
  $csproj = Join-Path $repo "tests\$p\$p.csproj"
  dotnet test $csproj --configuration Release
  if ($LASTEXITCODE -ne 0) { throw "Falha nos testes: $p" }
}
```

**Evidência coletada:** o Consumer teve **150 testes aprovados e 0 falhas** após a correção final, e os outros três projetos de testes acima terminaram sem código de erro reportado. Isso não implica que smoke tests individuais ou todas as integrações externas tenham sido homologados.

## 7. Cadastro documental — interface observada

- Método: `POST`
- Rota: `/api/analises-documentais`
- Corpo: `multipart/form-data`
- Campos usados no E2E: `nomeCompleto`, `cpf`, `email`, `Arquivo` (upload de imagem fictícia).
- Autenticação: token Bearer configurado no ambiente de desenvolvimento.
- Retorno observado: HTTP **201** e identificador GUID da análise.

Para reproduzir o fluxo integral, use apenas dados e documentos **fictícios**, com recursos locais exclusivos. Os scripts de homologação executados em 15/12/2026 criaram banco, tópicos, bucket e fila exclusivos por execução, registraram contexto e preservaram logs e recursos. A execução é deliberadamente **não idempotente**: não repita um mesmo script depois de uma falha sem inspecionar a auditoria e os recursos criados.

## 8. Resultado de negócio esperado

| Cenário | Evidência da execução local |
|---|---|
| Nome e CPF compatíveis | Análise concluída; ambos compatíveis. |
| CPF diferente do cadastro | `CpfCompativel = false`. |
| Nome diferente do cadastro | `NomeCompativel = false`. |
| CPF ausente | `CpfCompativel = null`, informação ausente registrada. |
| Imagem sem texto | Falha OCR, retentativas, DLQ Kafka e nenhuma Outbox de notificação. |

O documento sem texto foi tratado como **falha de processamento**. O teste **não** comprovou geração de `ResultadoAnalise.DocumentoLegivel = false` para esse cenário. Isso é uma decisão funcional a explicitar caso uma regra futura exija sempre retornar uma análise estruturada.

## 9. Diagnóstico e observabilidade

- Correlacione **`AnaliseId`** e **`EventoId`** entre API, Worker, MongoDB, Outbox e Consumer.
- Inspecione status da análise, resultado OCR/IA, registros da Outbox, controles de envio, mensagens visíveis/invisíveis e DLQ.
- Uma Outbox publicada **não** implica que a notificação foi consumida ou confirmada; são etapas distintas.
- Em caso de envio externo com resultado incerto, preserve o estado e encaminhe à **conciliação**, em vez de reenviar automaticamente.
- Nunca exponha conteúdo documental real, CPF completo, tokens, senhas ou credenciais nos artefatos de demonstração.

## 10. Escopo, limites e segurança

A homologação confirma um **MVP funcional local**, não prontidão operacional para produção. Não foram comprovadas integração real com AWS S3, SQS, SES, políticas IAM, monitoramento em nuvem, testes de carga ou segurança ofensiva.

Para eventual implantação real, é necessária uma etapa específica de provisionamento/autorizações, autenticação e gestão de segredos, observabilidade, idempotência, retry, tratamento de PII, retenção e testes com serviços reais. Essas tarefas **não devem ser inferidas como concluídas** a partir do E2E local.

## 11. Evidências e versão

- Referência do código consolidado: commit `5191a3c` (`feat(notificacoes): reforca resiliencia e validacao E2E do consumer`).
- Branch após o commit: `master`; `git status --short` vazio na execução informada.
- E2E principal: `FECHAMENTO_E2E_INTEGRADO_APROVADO` (`5ee70ca77164`).
- E2E regras + retomada: `FECHAMENTO_REGRAS_DOCUMENTAIS_RECUPERADO_OK` (`c67e4952b2f2`).
- Documentos de apoio: [docs/ARQUITETURA.md](docs/ARQUITETURA.md), [docs/HOMOLOGACAO.md](docs/HOMOLOGACAO.md).

> Documentação gerada para o estado homologado em **15/12/2026**. Antes de integrar estes arquivos, revise os caminhos/configurações no checkout atual e não substitua documentação existente sem comparação.


## Homologação e validação técnica

Os resultados consolidados dos testes, as decisões
arquiteturais, os controles de segurança e as limitações
da solução estão disponíveis no
[Relatório Final de Homologação](docs/HOMOLOGACAO-FINAL.md).

Resumo das validações:

- 259 testes de regressão selecionados aprovados.
- Pipeline de análise documental homologado de ponta
  a ponta no ambiente local.
- Integração isolada do adaptador C# com Amazon SES
  validada quanto à aceitação do envio.
- Equivalência dos 20 arquivos de implementação
  homologados comprovada.
- Templates de configuração sanitizados.

A homologação funcional não representa aprovação
para operação em produção. As integrações AWS
completas e as ressalvas de segurança permanecem
documentadas no relatório.
