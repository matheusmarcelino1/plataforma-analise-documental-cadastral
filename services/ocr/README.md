# Servico de OCR

Servico HTTP de extracao de texto utilizando FastAPI e PaddleOCR.

## 1. Ambiente de referencia

Ambiente utilizado na validacao local:

- Windows
- Python 3.13.17
- FastAPI 0.165.0
- Uvicorn 0.54.0
- PaddleOCR 3.7.0
- PaddlePaddle 3.2.0

As dependencias principais estao em requirements.txt.

A instalacao e a execucao em um ambiente virtual novo foram validadas localmente em 11/12/2026.

## 2. Pre-requisitos

- Python 3.13 de 64 bits.
- PowerShell.
- Acesso a internet para instalar dependencias.
- Porta 8001 disponivel.

O PaddleOCR tambem pode precisar baixar modelos de reconhecimento
de texto durante a primeira inicializacao.

## 3. Acessar a pasta do OCR

No PowerShell:

    cd C:\Projetos\AnaliseDocumental-Publicacao\services\ocr

## 4. Criar ambiente virtual

Execute:

    py -3.13 -m venv .venv

O ambiente virtual sera criado na pasta services/ocr/.venv.

Nao e necessario ativa-lo manualmente.

## 5. Instalar dependencias

Execute:

    .\.venv\Scripts\python.exe -m pip install -r requirements.txt

O requirements.txt fixa as dependencias principais verificadas
no ambiente funcional.

As dependencias transitivas nao estao completamente fixadas.

## 6. Iniciar servidor OCR

Execute:

    .\.venv\Scripts\python.exe -m uvicorn app:app --host 127.0.0.1 --port 8001

O servidor utiliza a instancia FastAPI declarada em app.py.

Se a documentacao automatica estiver habilitada,
ela podera ser acessada em:

    http://127.0.0.1:8001/docs

Consulte app.py para identificar as rotas e os parametros.

## 7. Integracao com a plataforma .NET

O Worker documental precisa conhecer o endereco do OCR.

Endereco de referencia para desenvolvimento local:

    http://127.0.0.1:8001

Confirme a configuracao correspondente no Worker.

## 8. Cuidados

- Nao versionar a pasta .venv.
- Nao publicar credenciais.
- Nao executar duas instancias na mesma porta.
- Nao utilizar o ambiente virtual antigo como dependencia.
- Verificar os downloads dos modelos PaddleOCR.
- Validar a instalacao limpa antes de considerar o OCR reproduzivel.

## 9. Validacao local executada

Data: 11/12/2026.

O ambiente virtual foi criado dentro deste repositorio:

    services/ocr/.venv

A instalacao foi realizada a partir do requirements.txt,
sem utilizar o ambiente virtual do projeto original.

Resultados observados:

- Python 3.13.17.
- Dependencias principais instaladas nas versoes esperadas.
- pip check: No broken requirements found.
- Nova instancia do OCR iniciada na porta 8002.
- GET /openapi.json: HTTP 200.
- POST /ocr com campo multipart "arquivo": HTTP 200.
- Imagem PNG ficticia processada com sucesso.
- Tres termos esperados reconhecidos.

Texto extraido:

    DOCUMENTO FICTICIO
    VALIDACAO OCR
    TESTE 231

Resposta JSON:

    {"texto":"DOCUMENTO FICTICIO\nVALIDACAO OCR\nTESTE 231","confiancaMedia":99.9}

A confianca media informada pelo servico foi de 99,9%.

A instancia original na porta 8001 nao foi alterada
durante a validacao.

## 10. Limitacoes da reproducao

Esta validacao comprova a instalacao das dependencias Python
e o processamento de uma imagem no novo ambiente virtual.

Entretanto, os modelos PP-OCRv6_medium_det e
PP-OCRv6_medium_rec foram carregados do cache global
do Windows, localizado fora deste repositorio.

Portanto, ainda nao foi comprovada a instalacao em uma
maquina sem cache de modelos preexistente.

O requirements.txt fixa as dependencias principais,
mas nao todas as dependencias transitivas.

Uma validacao futura deve executar a instalacao em outra
maquina ou ambiente limpo, incluindo a obtencao dos modelos.
