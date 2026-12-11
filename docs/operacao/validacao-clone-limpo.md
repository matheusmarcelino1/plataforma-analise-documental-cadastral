# Validacao de clone limpo

**Projeto:** Plataforma de Analise Documental Cadastral
**Data:** 11/12/2026
**Commit validado:** 94bf2b672
**Resultado:** Validacao parcial de reprodutibilidade aprovada

## 1. Objetivo

Verificar se o codigo publicado no GitHub pode ser
recuperado, compilado e testado sem utilizar os arquivos
locais de configuracao do projeto original.

## 2. Obtencao do codigo

O repositorio foi clonado diretamente do GitHub em uma
nova pasta, separada do projeto original e da pasta
utilizada para publicacao.

Resultados:

- Clone concluido com sucesso.
- Commit esperado identificado.
- Solucao .NET encontrada.
- Docker Compose encontrado.
- Configuracao do ElasticMQ encontrada.
- Codigo e documentacao do OCR presentes.
- Quatro modelos appsettings.example.json presentes.
- Nenhum arquivo .env local incluido.
- Nenhum appsettings.Development.json local incluido.
- Arvore de trabalho Git limpa.

## 3. Validacao .NET

Ambiente utilizado:

- SDK instalado: .NET 11.0.100.
- Target framework dos projetos: net10.0.

Comandos executados:

    dotnet restore AnaliseDocumental.slnx

    dotnet build AnaliseDocumental.slnx --no-restore

    dotnet test AnaliseDocumental.slnx --no-build --no-restore

Resultados:

| Verificacao | Resultado |
| --- | --- |
| Restore NuGet | Aprovado |
| Build da solucao | Aprovado |
| Domain.Tests | 23 aprovados |
| Application.Tests | 13 aprovados |
| Infrastructure.Tests | 10 aprovados |
| Consumer.Tests | 58 aprovados |
| Total | 104 aprovados |
| Falhas | 0 |
| Ignorados | 0 |
| Git apos os testes | Limpo |

A compilacao utilizou o SDK 11 para projetos net10.0.
A validacao exclusiva com SDK 10 ainda nao foi executada.

O cache NuGet local pode ter sido utilizado.

## 4. Validacao Docker Compose

O arquivo compose.yaml do clone foi interpretado com
sucesso sem iniciar containers.

Servicos identificados:

- mongodb
- minio
- kafka
- kafka-ui
- sqs

O Compose resolveu corretamente:

- Volume persistente do ElasticMQ.
- Configuracao infra/elasticmq.conf do proprio clone.
- Montagem da configuracao em modo somente leitura.

Foi utilizado um valor ficticio e temporario para
MINIO_ROOT_PASSWORD durante a verificacao.

Nenhum container foi criado, parado ou modificado.

## 5. Limites do isolamento

Uma segunda infraestrutura Docker nao foi iniciada.

A auditoria identificou:

- Quatro conflitos de nomes de containers.
- Cinco portas publicadas ja ocupadas.
- Kafka com listeners ligados ao ambiente original.
- Consumer com regras especificas para SQS local na porta 9324.

Na medicao realizada, o computador apresentou:

- RAM total aproximada: 13,7 GB.
- RAM livre aproximada: 2,6 GB.

Por seguranca, decidiu-se nao executar simultaneamente
uma segunda infraestrutura completa.

## 6. Validacao do OCR

Em uma etapa separada, realizada no repositorio de
publicacao, foi criado um novo ambiente virtual Python.

O FastAPI iniciou na porta 8002 e processou uma imagem
ficticia, retornando HTTP 200 e reconhecendo tres termos.

Essa validacao nao foi repetida dentro do clone limpo.

Os modelos foram carregados do cache global do computador,
portanto a obtencao em ambiente sem cache permanece pendente.

Consulte services/ocr/README.md.

## 7. Pendencias

- Executar a infraestrutura completa em ambiente isolado.
- Validar provisionamento de buckets e topicos.
- Executar o fluxo ponta a ponta a partir do clone.
- Validar instalacao dos modelos OCR sem cache anterior.
- Verificar reproducao em outra maquina.
- Validar infraestrutura AWS real, IAM e envio via SES.
- Avaliar fixacao das imagens Docker em versoes imutaveis.

## 8. Conclusao

O clone publicado foi recuperado, compilado e testado
com sucesso, com 104 testes automatizados aprovados.

O Docker Compose tambem foi validado estaticamente,
com resolucao dos cinco servicos e suas configuracoes.

Esses resultados comprovam a reproducibilidade do codigo
e dos testes no computador utilizado, mas ainda nao
comprovam a instalacao e execucao integral em ambiente novo.
