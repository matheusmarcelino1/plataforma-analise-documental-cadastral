# Plataforma de Análise Documental Cadastral

Plataforma backend desenvolvida em .NET 10 para recebimento, armazenamento e análise assíncrona de documentos cadastrais utilizando OCR e inteligência artificial.

## Tecnologias

- C# e ASP.NET Core
- MongoDB
- Apache Kafka
- MinIO / Amazon S3
- PaddleOCR
- Ollama / Llama3
- Amazon SQS / ElasticMQ
- Amazon SES / simulador de e-mail
- Docker Compose
- xUnit e Moq

## Arquitetura

1. A API recebe os dados cadastrais e o documento.
2. O documento é armazenado no MinIO/S3.
3. Os metadados são persistidos no MongoDB.
4. Um evento é publicado no Kafka.
5. O Worker consome o evento e executa OCR e análise com IA.
6. O resultado é persistido no MongoDB.
7. Um fluxo de Outbox publica notificações no SQS.
8. O Consumer processa notificações com controle de idempotência.
9. Falhas recorrentes podem ser encaminhadas à DLQ.

## Pré-requisitos

- .NET SDK 10
- Docker Desktop
- MongoDB, Kafka, MinIO e ElasticMQ
- PaddleOCR
- Ollama com o modelo configurado

## Configuração

Crie um arquivo `.env` a partir de `.env.example` e configure
os valores locais. O exemplo inclui `MINIO_ROOT_PASSWORD`.

Cada projeto executável possui seu próprio modelo de configuração:

- `src/AnaliseDocumental.Api/appsettings.example.json`
- `src/AnaliseDocumental.Worker/appsettings.example.json`
- `src/AnaliseDocumental.Notificacoes.Worker/appsettings.example.json`
- `src/AnaliseDocumental.Notificacoes.Consumer/appsettings.example.json`

Copie cada modelo para `appsettings.Development.json` na mesma
pasta e revise as configurações conforme seu ambiente.

Principais seções utilizadas:

| Projeto | Configurações |
| --- | --- |
| API | MongoDb, Storage, Kafka |
| Worker documental | MongoDb, S3, Kafka, PaddleOcr, Ollama |
| Worker de notificações | MongoDb, Sqs |
| Consumer | MongoDb, Sqs, Notificacoes |

Os exemplos contêm valores ilustrativos. É necessário validar
endereços, nomes de filas, tópicos Kafka, buckets, credenciais
locais e demais parâmetros antes da execução.

Não publique `.env`, credenciais ou documentos cadastrais.

## Infraestrutura

O `compose.yaml` define cinco serviços:

- MongoDB: porta 27017.
- Kafka: porta 9092.
- MinIO: portas 9000 e 9001.
- ElasticMQ (SQS local): porta 9324.
- Kafka UI: interface para inspeção do Kafka.

O ElasticMQ utiliza `infra/elasticmq.conf`, que define
a fila principal, a fila isolada de testes e suas DLQs.

### Instalação nova

Em uma máquina sem containers anteriores do projeto, valide:

    docker compose -f compose.yaml config --quiet

Depois configure `.env` e inicie:

    docker compose -f compose.yaml up -d

Verifique os serviços:

    docker compose -f compose.yaml ps

Antes de executar o fluxo completo, confirme que os buckets
do MinIO e os tópicos Kafka exigidos pelas aplicações existem.

### Ambiente de desenvolvimento já existente

O ambiente utilizado na validação foi criado pelo projeto
Docker Compose `analisedocumental`, inicialmente na pasta
`C:\Projetos\AnaliseDocumental`.

Não execute `docker compose up` indiscriminadamente em outra
pasta enquanto esses containers estiverem ativos: nomes de
containers e portas podem entrar em conflito.

Também não utilize `docker compose down -v` no ambiente
funcional, pois esse comando pode excluir volumes de dados.

A integração do ElasticMQ ao Compose publicado foi validada
estaticamente com `docker compose config`; ainda não foi
executada uma instalação completa a partir de um clone limpo.

## Execução

### 1. Preparar OCR

O OCR utiliza Python 3.13, FastAPI e PaddleOCR.

Consulte `services/ocr/README.md` para instalar as dependências
no ambiente virtual e verificar os pré-requisitos.

Na pasta `services/ocr`, inicie:

    .\.venv\Scripts\python.exe -m uvicorn app:app --host 127.0.0.1 --port 8001

Verifique:

    http://127.0.0.1:8001/health

O endpoint de processamento é `POST /ocr`, com arquivo enviado
por `multipart/form-data` no campo `arquivo`.

### 2. Preparar Ollama

Instale e inicie o Ollama. O ambiente validado utilizou
o modelo `llama3:8b`.

Confirme que o modelo está disponível:

    ollama list

Caso ainda não esteja disponível, obtenha o modelo configurado
para o Worker e verifique o endereço da API local do Ollama.

### 3. Preparar aplicações .NET

Utilize .NET SDK 10 e configure os arquivos
`appsettings.Development.json`.

Ajuste o Worker documental para acessar o OCR e o Ollama.

Garanta que API, Workers e Consumer utilizem os mesmos
recursos locais previstos para a integração.

### 4. Iniciar aplicações

Em terminais separados, a partir da raiz do repositório:

    dotnet run --project ./src/AnaliseDocumental.Api

    dotnet run --project ./src/AnaliseDocumental.Worker

    dotnet run --project ./src/AnaliseDocumental.Notificacoes.Worker

O Consumer possui uma política de segurança para impedir
execução em ambientes não autorizados.

Para a integração local validada, devem ser utilizados
o ambiente Development, o banco `analise_documental`,
o ElasticMQ em `http://127.0.0.1:9324` e a fila:

    http://127.0.0.1:9324/000000000000/analise-documental-notificacoes

Também são necessários:

    Notificacoes:Consumer:PermitirIntegracaoLocal = true
    Notificacoes:Email:Provedor = Simulado
    Notificacoes:Email:PermitirEnvioReal = false

Esses valores devem ser configurados no ambiente do processo
ou no arquivo de configuração local correspondente.

Use credenciais fictícias para o emulador SQS local; não
utilize credenciais AWS reais para o teste de integração.

Com essas configurações verificadas, inicie:

    dotnet run --project ./src/AnaliseDocumental.Notificacoes.Consumer

O modo de testes isolado utiliza outro banco e outra fila.
Consulte a política de execução para suas restrições completas.

### 5. Teste integrado

A API recebe dados cadastrais e um documento, que percorre
o fluxo Kafka, OCR, IA, MongoDB, Outbox e SQS.

A validação local com envio simulado está documentada em:

`docs/operacao/validacao-e2e-local.md`

## Testes

Para executar os testes automatizados:

    dotnet test ./AnaliseDocumental.slnx

Última execução completa validada em 11/12/2026:

- Domain: 23 testes aprovados.
- Application: 13 testes aprovados.
- Infrastructure: 10 testes aprovados.
- Consumer de notificações: 58 testes aprovados.

**Total: 104 testes aprovados, sem falhas ou testes ignorados.**

Essa validação cobre os testes automatizados da solução,
não substituindo testes de infraestrutura e homologação.

## Resiliência

O projeto contempla Outbox, idempotência, retry, DLQ, conciliação de envios incertos e logs com identificadores de correlação.

O envio real pelo Amazon SES permanece desabilitado por padrão.

## Documentação

- `docs/arquitetura-tecnica.md` — arquitetura da plataforma.
- `docs/operacao/investigacao-dlq.md` — investigação de falhas e DLQ.
- `docs/operacao/validacao-e2e-local.md` — evidência do teste integrado.
- `docs/operacao/validacao-clone-limpo.md` — validação do clone, build, testes e limitações.
- `docs/aws/iam-ses-envio.template.json` — modelo de política IAM.
- `services/ocr/README.md` — instalação, execução e validação do OCR.
- `services/ocr/requirements.txt` — dependências principais do OCR.

## Observações

O fluxo ponta a ponta foi validado em ambiente local,
utilizando ElasticMQ e envio de e-mail simulado.

O OCR também foi instalado e testado em um ambiente virtual
Python novo dentro do repositório publicado.

Entretanto, os modelos do PaddleOCR foram carregados do cache
global existente no computador.

Ainda permanecem pendentes:

- Validar a instalação integral em um clone limpo.
- Validar a obtenção dos modelos OCR sem cache anterior.
- Verificar os procedimentos de provisionamento de buckets
  e tópicos em um ambiente novo.
- Validar a infraestrutura e as permissões AWS reais.
- Revisar versões de imagens Docker que utilizam `latest`.

**Este projeto não representa uma implantação pronta para produção.**
