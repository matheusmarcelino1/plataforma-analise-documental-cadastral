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

Copie o arquivo .env.example para .env e configure as variáveis locais.

Os quatro projetos executáveis possuem arquivos appsettings.example.json.

Utilize esses modelos para criar os arquivos appsettings.Development.json e ajuste as configurações para seu ambiente.

Os modelos contêm valores ilustrativos e precisam de validação antes da execução.

Não publique credenciais ou documentos cadastrais.

## Infraestrutura

Validar o Docker Compose:

    docker compose -f compose.yaml config --quiet

Iniciar os serviços:

    docker compose -f compose.yaml up -d

## Execução

Em terminais separados, execute:

    dotnet run --project ./src/AnaliseDocumental.Api

    dotnet run --project ./src/AnaliseDocumental.Worker

    dotnet run --project ./src/AnaliseDocumental.Notificacoes.Worker

    dotnet run --project ./src/AnaliseDocumental.Notificacoes.Consumer

Configure DOTNET_ENVIRONMENT e ASPNETCORE_ENVIRONMENT como Development quando necessário.

## Testes

    dotnet test ./AnaliseDocumental.slnx

Última execução completa registrada: 84 testes aprovados.

## Resiliência

O projeto contempla Outbox, idempotência, retry, DLQ, conciliação de envios incertos e logs com identificadores de correlação.

O envio real pelo Amazon SES permanece desabilitado por padrão.

## Documentação

- docs/arquitetura-tecnica.md
- docs/operacao/investigacao-dlq.md
- docs/aws/iam-ses-envio.template.json

## Observações

O projeto foi validado em ambiente local durante o desenvolvimento.

A execução integral após um novo clone e a integração com uma conta AWS real ainda precisam ser verificadas.

Não é uma implantação pronta para produção.
