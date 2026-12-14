#requires -Version 5.1
<#
Executor E2E versionavel: fluxo local e isolado.
Requer os containers/servicos locais das etapas 309-317.
Nao faz push/commit, nao apaga recursos, nao envia e-mails reais.
Este arquivo e um script real (nao um bloco & { }), portanto variaveis
$script: referenciam corretamente o escopo do executor.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$verificador = Join-Path $repo 'tools\e2e\Test-AnaliseDocumentalE2E.ps1'
$id = [Guid]::NewGuid().ToString('N').Substring(0,12)
$sufixoFila = [Guid]::NewGuid().ToString('N').Substring(0,8)
$banco = "analise_documental_e2e_$id"
$topico = "ad-e2e-documentos-$id"
$dlq = "$topico.dlq"
$bucket = "ad-e2e-$id"
$grupo = "ad-e2e-worker-$id"
$filaNome = "ad-e2e-notificacoes-$id-$sufixoFila"
$pasta = Join-Path $env:TEMP "AD318_$id"
$contextoPath = Join-Path $pasta 'contexto.json'
$imagem = Join-Path $pasta 'documento-ficticio.png'
$apiDir = Join-Path $repo 'src\AnaliseDocumental.Api'
$workerDir = Join-Path $repo 'src\AnaliseDocumental.Worker'
$publisherDir = Join-Path $repo 'src\AnaliseDocumental.Notificacoes.Worker'
$consumerDir = Join-Path $repo 'src\AnaliseDocumental.Notificacoes.Consumer'

$script:processos = @{}
$script:contexto = [ordered]@{
    Identificador = $id
    Banco = $banco
    Topico = $topico
    TopicoDlq = $dlq
    Bucket = $bucket
    WorkerGroupId = $grupo
    FilaSqsNome = $filaNome
    FilaSqsUrl = $null
    EmailFicticio = "joao.$id@example.com"
    HttpCadastro = $null
    AnaliseId = $null
    EventoNotificacaoId = $null
    Estado = 'Preparacao'
}

function Salvar-Contexto([string]$estado) {
    # Atribuicao por indice de OrderedDictionary, sem setar propriedade
    # em um objeto que pertence a outro escopo.
    $script:contexto['Estado'] = $estado
    $script:contexto | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath $contextoPath -Encoding UTF8
}

function Codigos([string]$valor) {
    return (@($valor.ToCharArray() | ForEach-Object { [int]$_ }) -join ',')
}

function Hash-Hex([byte[]]$bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Hmac-Bytes([byte[]]$chave,[string]$mensagem) {
    $hmac = [System.Security.Cryptography.HMACSHA256]::new($chave)
    try {
        $dados = [System.Text.Encoding]::UTF8.GetBytes($mensagem)
        return ,($hmac.ComputeHash($dados))
    }
    finally { $hmac.Dispose() }
}

function Base64Url([byte[]]$bytes) {
    return [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+','-').Replace('/','_')
}

function Novo-Jwt([string]$issuer,[string]$audience,[string]$secret) {
    $agora = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $header = @{alg='HS256';typ='JWT'} | ConvertTo-Json -Compress
    $payload = @{
        iss=$issuer;aud=$audience;sub='usuario-e2e'
        iat=$agora;nbf=($agora-5);exp=($agora+3600)
        role='Administrador'
    } | ConvertTo-Json -Compress
    $parte1 = Base64Url ([Text.Encoding]::UTF8.GetBytes($header))
    $parte2 = Base64Url ([Text.Encoding]::UTF8.GetBytes($payload))
    $assinatura = Base64Url (Hmac-Bytes ([Text.Encoding]::UTF8.GetBytes($secret)) "$parte1.$parte2")
    return "$parte1.$parte2.$assinatura"
}

function Criar-BucketLocal([string]$nome,[string]$accessKey,[string]$secretKey) {
    # PUT Bucket S3 Signature V4 somente para o endpoint 127.0.0.1:9000.
    $agora = [DateTime]::UtcNow
    $data = $agora.ToString('yyyyMMdd')
    $dataHora = $agora.ToString('yyyyMMddTHHmmssZ')
    $regiao = 'us-east-1'
    $servico = 's3'
    $hostLocal = '127.0.0.1:9000'
    $hashVazio = Hash-Hex ([byte[]]::new(0))
    $cabecalhos = "host:$hostLocal`nx-amz-content-sha256:$hashVazio`nx-amz-date:$dataHora`n"
    $assinados = 'host;x-amz-content-sha256;x-amz-date'
    $requisicao = "PUT`n/$nome`n`n$cabecalhos`n$assinados`n$hashVazio"
    $escopo = "$data/$regiao/$servico/aws4_request"
    $hashRequisicao = Hash-Hex ([Text.Encoding]::UTF8.GetBytes($requisicao))
    $stringAssinatura = "AWS4-HMAC-SHA256`n$dataHora`n$escopo`n$hashRequisicao"
    $chaveData = Hmac-Bytes ([Text.Encoding]::UTF8.GetBytes("AWS4$secretKey")) $data
    $chaveRegiao = Hmac-Bytes $chaveData $regiao
    $chaveServico = Hmac-Bytes $chaveRegiao $servico
    $chaveFinal = Hmac-Bytes $chaveServico 'aws4_request'
    $assinatura = [BitConverter]::ToString(
        (Hmac-Bytes $chaveFinal $stringAssinatura)
    ).Replace('-','').ToLowerInvariant()
    $autorizacao = "AWS4-HMAC-SHA256 Credential=$accessKey/$escopo, SignedHeaders=$assinados, Signature=$assinatura"
    $resposta = Invoke-WebRequest -Uri "http://$hostLocal/$nome" -Method Put `
        -Headers @{
            'x-amz-date'=$dataHora
            'x-amz-content-sha256'=$hashVazio
            Authorization=$autorizacao
        } -Body ([byte[]]::new(0)) -UseBasicParsing -TimeoutSec 20
    if ($resposta.StatusCode -notin @(200,204)) {
        throw 'MinIO nao confirmou a criacao do bucket.'
    }
}

function Requisitar-Sqs([string]$url,[string]$corpo) {
    return Invoke-WebRequest -Uri $url -Method Post -Body $corpo `
        -ContentType 'application/x-www-form-urlencoded' `
        -UseBasicParsing -TimeoutSec 15
}

function Consultar-Fila([string]$url) {
    $resposta = Requisitar-Sqs $url (
        'Action=GetQueueAttributes' +
        '&AttributeName.1=ApproximateNumberOfMessages' +
        '&AttributeName.2=ApproximateNumberOfMessagesNotVisible' +
        '&Version=2012-11-05'
    )
    if ($resposta.StatusCode -ne 200) { throw 'Erro ao consultar ElasticMQ.' }
    [xml]$xml = $resposta.Content
    $valores = @{}
    foreach ($a in @($xml.SelectNodes("//*[local-name()='Attribute']"))) {
        $n = $a.SelectSingleNode("./*[local-name()='Name']")
        $v = $a.SelectSingleNode("./*[local-name()='Value']")
        if ($null -ne $n -and $null -ne $v) { $valores[$n.InnerText] = $v.InnerText }
    }
    $v1 = 'ApproximateNumberOfMessages'
    $v2 = 'ApproximateNumberOfMessagesNotVisible'
    if (-not $valores.ContainsKey($v1) -or -not $valores.ContainsKey($v2)) {
        throw 'Atributos SQS incompletos.'
    }
    return [pscustomobject]@{ Visiveis=[int]$valores[$v1]; Invisiveis=[int]$valores[$v2] }
}

function Consultar-Mongo {
    # Sem aspas literais em --eval: evita a remocao pelo docker exec/mongosh.
    $js = @'
const banco = String.fromCharCode(__BANCO__);
const d = db.getSiblingDB(banco);
const aa = d.getCollection(String.fromCharCode(__ANALISES__)).find({}).limit(2).toArray();
const oo = d.getCollection(String.fromCharCode(__OUTBOX__)).find({}).limit(2).toArray();
const a = aa.length === 1 ? aa[0] : null;
const o = oo.length === 1 ? oo[0] : null;
let msg = null;
try { if (o && o.MensagemJson) msg = JSON.parse(o.MensagemJson); } catch(e) {}
const eventoId = msg ? String(msg.eventoId) : null;
const c = eventoId
    ? d.getCollection(String.fromCharCode(__CONTROLE__)).findOne({_id:eventoId})
    : null;
const p = eventoId
    ? d.getCollection(String.fromCharCode(__PROCESSADAS__)).findOne({_id:eventoId})
    : null;
const r = a ? a.ResultadoAnalise : null;
print(String.fromCharCode(65,68,51,49,56,95,74,83,79,78,61) + JSON.stringify({
  totalAnalises: aa.length,
  status: a ? Number(a.Status) : null,
  temOcr: Boolean(a && a.TextoExtraido && String(a.TextoExtraido).trim().length > 0),
  temResultado: Boolean(r),
  nomeCompativel: r ? r.NomeCompativel : null,
  cpfCompativel: r ? r.CpfCompativel : null,
  totalOutbox: oo.length,
  eventoId: eventoId,
  outboxPublicada: Boolean(o && o.DataPublicacaoUtc != null),
  tentativas: o ? o.Tentativas : null,
  outboxReservada: Boolean(o && (o.TokenReserva != null || o.ReservadoAteUtc != null)),
  controleEstado: c ? String(c.Estado) : null,
  controleConfirmado: Boolean(c && c.ConfirmadoEmUtc),
  processado: Boolean(p),
  tipoProcessamento: p ? String(p.TipoProcessamento) : null
}));
'@
    $substituicoes = @{
        '__BANCO__'=(Codigos $banco)
        '__ANALISES__'=(Codigos 'analises_documentais')
        '__OUTBOX__'=(Codigos 'outbox_notificacoes')
        '__CONTROLE__'=(Codigos 'controle_envio_notificacoes_teste')
        '__PROCESSADAS__'=(Codigos 'notificacoes_processadas_teste')
    }
    foreach ($chave in $substituicoes.Keys) {
        $js = $js.Replace($chave,$substituicoes[$chave])
    }
    $saida = @(docker exec analise-documental-mongodb mongosh --quiet --eval $js)
    if ($LASTEXITCODE -ne 0) { throw 'Falha na consulta MongoDB.' }
    $linha = $saida | Where-Object { $_ -like 'AD318_JSON=*' } | Select-Object -Last 1
    if (-not $linha) { throw 'JSON de resposta MongoDB ausente.' }
    return ($linha.Substring('AD318_JSON='.Length) | ConvertFrom-Json)
}

function Iniciar-Servico(
    [string]$nome,[string]$diretorio,[string]$dll,[hashtable]$variaveis
) {
    if (-not (Test-Path -LiteralPath $dll)) { throw "DLL inexistente: $nome" }
    $anteriores = @{}
    try {
        foreach ($chave in $variaveis.Keys) {
            $anteriores[$chave] = [Environment]::GetEnvironmentVariable($chave,'Process')
            [Environment]::SetEnvironmentVariable($chave,$variaveis[$chave],'Process')
        }
        $p = Start-Process -FilePath 'dotnet' -ArgumentList ('"{0}"' -f $dll) `
            -WorkingDirectory $diretorio `
            -RedirectStandardOutput (Join-Path $pasta "$nome.out.log") `
            -RedirectStandardError (Join-Path $pasta "$nome.err.log") `
            -WindowStyle Hidden -PassThru
        $script:processos[$nome] = $p
        Write-Host "$nome iniciado. PID: $($p.Id)"
    }
    finally {
        foreach ($chave in $anteriores.Keys) {
            [Environment]::SetEnvironmentVariable($chave,$anteriores[$chave],'Process')
        }
    }
}

function Parar-Servico([string]$nome) {
    if (-not $script:processos.ContainsKey($nome)) { return }
    $p = $script:processos[$nome]
    try {
        $p.Refresh()
        if (-not $p.HasExited) {
            Stop-Process -Id $p.Id -Force
            $null = $p.WaitForExit(5000)
        }
        Write-Host "$nome encerrado."
    }
    finally { $script:processos.Remove($nome) }
}

function Esperar-Condicao([string]$descricao,[scriptblock]$condicao,[int]$tentativas=100) {
    for ($i=1; $i -le $tentativas; $i++) {
        if (& $condicao) {
            Write-Host "${descricao}: OK"
            return
        }
        Start-Sleep -Seconds 3
    }
    throw "Condicao nao confirmada: $descricao"
}

Write-Host "`n===== ETAPA 318 CORRIGIDA ====="
Write-Host 'EXECUTOR E2E VERSIONADO'
Write-Host "Identificador unico: $id"

try {
    Write-Host "`n===== 1. VALIDANDO GIT ====="
    $head = git -C $repo rev-parse --short=7 HEAD
    $branch = git -C $repo branch --show-current
    $status = @(git -C $repo status --porcelain --untracked-files=all)
    if ($LASTEXITCODE -ne 0 -or $branch -ne 'master' -or
        $status.Count -ne 0) {
        throw 'Repositorio nao esta na branch master ou possui alteracoes. Execucao bloqueada.'
    }
    git -C $repo merge-base --is-ancestor a113e3b HEAD
    if ($LASTEXITCODE -ne 0) {
        throw 'Commit de base a113e3b nao pertence ao historico atual. Execucao bloqueada.'
    }
    if (-not (Test-Path -LiteralPath $verificador)) {
        throw 'Verificador da Etapa 317 nao encontrado.'
    }
    Write-Host "HEAD $head e Git limpo: OK"
    Write-Host 'Verificador 317: OK'

    Write-Host "`n===== 2. SERVICOS LOCAIS ====="
    foreach ($container in @(
        'analise-documental-mongodb','analise-documental-kafka',
        'analise-documental-minio','analise-documental-sqs'
    )) {
        $s = docker inspect --format '{{.State.Status}}' $container
        if ($LASTEXITCODE -ne 0 -or $s -ne 'running') {
            throw "Container inativo: $container"
        }
        Write-Host "${container}: OK"
    }
    foreach ($url in @(
        'http://127.0.0.1:8000/openapi.json',
        'http://127.0.0.1:11434/api/tags',
        'http://127.0.0.1:9000/minio/health/live'
    )) {
        $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10
        if ($r.StatusCode -ne 200) { throw "Endpoint indisponivel: $url" }
    }
    $modelos = Invoke-RestMethod -Uri 'http://127.0.0.1:11434/api/tags' -TimeoutSec 10
    if (@($modelos.models.name) -notcontains 'llama3:8b') {
        throw 'Modelo llama3:8b indisponivel.'
    }
    Write-Host 'OCR, Ollama, MinIO: OK'

    Write-Host "`n===== 3. CONFIGURACAO ====="
    $config = Get-Content (Join-Path $apiDir 'appsettings.Development.json') -Raw |
        ConvertFrom-Json
    $fonte = [IO.File]::ReadAllText((Join-Path $apiDir 'Program.cs'))
    $accessKey = [string]$config.Storage.AccessKey
    $secretKey = [string]$config.Storage.SecretKey
    if ([string]::IsNullOrWhiteSpace($accessKey) -or
        [string]::IsNullOrWhiteSpace($secretKey)) {
        throw 'Credenciais locais do MinIO ausentes.'
    }
    $jwtConfig = @{}
    foreach ($nome in @('jwtIssuer','jwtAudience','jwtSigningKey')) {
        $padrao = 'var\s+' + $nome +
            '\s*=\s*builder\.Configuration\[\s*"([^"]+)"\s*\]'
        $matchesJwt = @([regex]::Matches($fonte,$padrao))
        if ($matchesJwt.Count -ne 1) {
            throw "Chave JWT nao localizada: $nome"
        }
        $jwtConfig[$nome] = $matchesJwt[0].Groups[1].Value
    }
    $politica = [IO.File]::ReadAllText(
        (Join-Path $consumerDir 'Seguranca\PoliticaExecucaoConsumerE2e.cs')
    )
    if ($politica -notmatch 'analise_documental_e2e_' -or
        $politica -notmatch '127\.0\.0\.1:9324' -or
        $politica -notmatch 'Simulado') {
        throw 'Politica E2E esperada nao encontrada.'
    }
    Write-Host 'JWT, politica E2E, credenciais locais: OK (segredos omitidos)'

    Write-Host "`n===== 4. COMPILACAO ====="
    foreach ($dir in @($apiDir,$workerDir,$publisherDir,$consumerDir)) {
        $projeto = Get-ChildItem -LiteralPath $dir -Filter '*.csproj' |
            Select-Object -First 1
        if (-not $projeto) { throw "Projeto ausente: $dir" }
        dotnet build $projeto.FullName --configuration Release --no-restore --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw "Build falhou: $($projeto.Name)" }
        Write-Host "$($projeto.BaseName): OK"
    }

    Write-Host "`n===== 5. CONTEXTO ====="
    New-Item -ItemType Directory -Path $pasta -Force | Out-Null
    Salvar-Contexto 'Preparacao'
    Write-Host "Contexto: $contextoPath"
    Write-Host "Banco: $banco"
    Write-Host "Topico: $topico"
    Write-Host "Bucket: $bucket"
    Write-Host "Fila: $filaNome"

    Write-Host "`n===== 6. CRIANDO RECURSOS EXCLUSIVOS ====="
    foreach ($nomeTopico in @($topico,$dlq)) {
        docker exec analise-documental-kafka /opt/kafka/bin/kafka-topics.sh `
            --bootstrap-server localhost:9092 --create `
            --topic $nomeTopico --partitions 1 --replication-factor 1
        if ($LASTEXITCODE -ne 0) { throw "Criacao Kafka falhou: $nomeTopico" }
    }
    Criar-BucketLocal $bucket $accessKey $secretKey
    $respostaFila = Requisitar-Sqs 'http://127.0.0.1:9324' (
        "Action=CreateQueue&QueueName=$filaNome&Version=2012-11-05"
    )
    [xml]$xmlFila = $respostaFila.Content
    $no = $xmlFila.SelectSingleNode("//*[local-name()='QueueUrl']")
    if ($null -eq $no) { throw 'URL SQS nao retornada.' }
    $filaUrl = $no.InnerText
    $uriFila = $null
    if (-not [Uri]::TryCreate($filaUrl,[UriKind]::Absolute,[ref]$uriFila)) {
        throw 'URL SQS invalida.'
    }
    if ($uriFila.Scheme -ne 'http' -or
        $uriFila.Host -notin @('localhost','127.0.0.1') -or
        $uriFila.Port -ne 9324 -or
        $uriFila.AbsolutePath -cne "/000000000000/$filaNome" -or
        $uriFila.UserInfo -ne '' -or $uriFila.Query -ne '' -or
        $uriFila.Fragment -ne '') {
        throw 'Fila retornada nao corresponde ao teste local.'
    }
    $filaInicial = Consultar-Fila $filaUrl
    if ($filaInicial.Visiveis -ne 0 -or $filaInicial.Invisiveis -ne 0) {
        throw 'Fila E2E nao esta vazia.'
    }
    $script:contexto['FilaSqsUrl'] = $filaUrl
    Salvar-Contexto 'RecursosCriados'
    Write-Host 'Kafka, MinIO e ElasticMQ exclusivos: OK'

    Write-Host "`n===== 7. IMAGEM FICTICIA ====="
    Add-Type -AssemblyName System.Drawing
    $bitmap = [System.Drawing.Bitmap]::new(1500,750)
    $grafico = [System.Drawing.Graphics]::FromImage($bitmap)
    $fonteImagem = [System.Drawing.Font]::new('Arial',46,[System.Drawing.FontStyle]::Bold)
    try {
        $grafico.Clear([System.Drawing.Color]::White)
        $linhas = @(
            'DOCUMENTO FICTICIO','NOME: JOAO EXEMPLO',
            'CPF: 111.444.777-35','TESTE AUTOMATIZADO E2E'
        )
        $y = 65
        foreach ($linha in $linhas) {
            $grafico.DrawString($linha,$fonteImagem,[System.Drawing.Brushes]::Black,
                [float]50,[float]$y)
            $y += 145
        }
        $bitmap.Save($imagem,[System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $grafico.Dispose()
        $fonteImagem.Dispose()
        $bitmap.Dispose()
    }
    Write-Host 'Documento PNG ficticio: OK'

    Write-Host "`n===== 8. API ISOLADA ====="
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    try {
        $listener.Start()
        $porta = [int]$listener.LocalEndpoint.Port
    }
    finally { $listener.Stop() }

    $bytesChave = [byte[]]::new(48)
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytesChave) }
    finally { $rng.Dispose() }
    $jwtSecret = [Convert]::ToBase64String($bytesChave)
    $issuer = 'analise-documental-e2e'
    $audience = 'analise-documental-e2e'
    $localMongo = 'mongodb://127.0.0.1:27017/?replicaSet=rs0'
    $apiVars = @{
        ASPNETCORE_ENVIRONMENT='Development'
        DOTNET_ENVIRONMENT='Development'
        ASPNETCORE_URLS="http://127.0.0.1:$porta"
        MongoDb__ConnectionString=$localMongo
        MongoDb__DatabaseName=$banco
        Storage__ServiceUrl='http://127.0.0.1:9000'
        Storage__AccessKey=$accessKey
        Storage__SecretKey=$secretKey
        Storage__BucketName=$bucket
        Kafka__BootstrapServers='127.0.0.1:9092'
        Kafka__DocumentoRecebidoTopic=$topico
    }
    $apiVars[$jwtConfig.jwtIssuer.Replace(':','__')] = $issuer
    $apiVars[$jwtConfig.jwtAudience.Replace(':','__')] = $audience
    $apiVars[$jwtConfig.jwtSigningKey.Replace(':','__')] = $jwtSecret
    $apiDll = Join-Path $apiDir 'bin\Release\net10.0\AnaliseDocumental.Api.dll'
    Iniciar-Servico 'api' $apiDir $apiDll $apiVars
    $baseUrl = "http://127.0.0.1:$porta"
    Esperar-Condicao 'API disponivel' {
        try {
            $r = Invoke-WebRequest -Uri "$baseUrl/openapi/v1.json" `
                -UseBasicParsing -TimeoutSec 3
            return $r.StatusCode -eq 200
        }
        catch { return $false }
    } 30

    Write-Host "`n===== 9. CADASTRO HTTP REAL ====="
    Add-Type -AssemblyName System.Net.Http
    $token = Novo-Jwt $issuer $audience $jwtSecret
    $cliente = [Net.Http.HttpClient]::new()
    $cliente.Timeout = [TimeSpan]::FromSeconds(90)
    $cliente.DefaultRequestHeaders.Authorization =
        [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer',$token)
    $form = [Net.Http.MultipartFormDataContent]::new()
    try {
        foreach ($campo in @(
            @{Nome='nomeCompleto';Valor='Joao Exemplo'},
            @{Nome='cpf';Valor='11144477735'},
            @{Nome='email';Valor=$script:contexto['EmailFicticio']}
        )) {
            $form.Add([Net.Http.StringContent]::new([string]$campo.Valor),$campo.Nome)
        }
        $conteudoArquivo = [Net.Http.ByteArrayContent]::new([IO.File]::ReadAllBytes($imagem))
        $conteudoArquivo.Headers.ContentType =
            [Net.Http.Headers.MediaTypeHeaderValue]::Parse('image/png')
        $form.Add($conteudoArquivo,'Arquivo','documento-ficticio.png')
        $resposta = $cliente.PostAsync(
            "$baseUrl/api/analises-documentais",$form
        ).GetAwaiter().GetResult()
        try {
            $statusCadastro = [int]$resposta.StatusCode
            $corpo = $resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        }
        finally { $resposta.Dispose() }
    }
    finally { $form.Dispose();$cliente.Dispose() }
    if ($statusCadastro -ne 201) {
        Write-Host "Cadastro HTTP: $statusCadastro"
        throw 'Cadastro da API nao aprovado. Verificar log da API.'
    }
    $cadastro = $corpo | ConvertFrom-Json
    $analiseId = [string]$cadastro.id
    $guid = [Guid]::Empty
    if (-not [Guid]::TryParse($analiseId,[ref]$guid)) {
        throw 'API retornou analiseId invalido.'
    }
    $script:contexto['HttpCadastro'] = 201
    $script:contexto['AnaliseId'] = $analiseId
    Salvar-Contexto 'CadastroAceito'
    Write-Host "HTTP 201, AnaliseId: $analiseId"
    Parar-Servico 'api'

    Write-Host "`n===== 10. KAFKA -> WORKER -> OCR -> IA ====="
    $workerVars = @{
        DOTNET_ENVIRONMENT='Development'
        MongoDb__ConnectionString=$localMongo
        MongoDb__DatabaseName=$banco
        S3__ServiceUrl='http://127.0.0.1:9000'
        S3__AccessKey=$accessKey
        S3__SecretKey=$secretKey
        S3__BucketName=$bucket
        Kafka__BootstrapServers='127.0.0.1:9092'
        Kafka__DocumentoRecebidoTopic=$topico
        Kafka__DocumentoRecebidoDlqTopic=$dlq
        Kafka__GroupId=$grupo
        Kafka__MaxTentativas='2'
        Kafka__IntervaloRetrySegundos='2'
        PaddleOcr__BaseUrl='http://127.0.0.1:8000'
        Ollama__BaseUrl='http://127.0.0.1:11434'
        Ollama__Model='llama3:8b'
    }
    $workerDll = Join-Path $workerDir 'bin\Release\net10.0\AnaliseDocumental.Worker.dll'
    Iniciar-Servico 'worker' $workerDir $workerDll $workerVars
    Esperar-Condicao 'Resultado OCR/IA no MongoDB' {
        $m = Consultar-Mongo
        return ($m.totalAnalises -eq 1 -and
            $m.status -eq 3 -and $m.temOcr -and $m.temResultado)
    } 100
    Esperar-Condicao 'Offset Kafka e lag zero' {
        # Erros transitorios: grupo pode ainda nao existir.
        $saida = @(docker exec analise-documental-kafka `
            /opt/kafka/bin/kafka-consumer-groups.sh `
            --bootstrap-server localhost:9092 --describe --group $grupo 2>$null)
        if ($LASTEXITCODE -ne 0) { return $false }
        $linha = $saida | Where-Object {
            $_ -match ('^\s*' + [regex]::Escape($grupo) +
                '\s+' + [regex]::Escape($topico) + '\s+')
        } | Select-Object -First 1
        if (-not $linha) { return $false }
        $p = $linha.Trim() -split '\s+'
        return ($p.Count -ge 6 -and $p[3] -eq '1' -and
            $p[4] -eq '1' -and $p[5] -eq '0')
    } 30
    Parar-Servico 'worker'
    $m = Consultar-Mongo
    if ($m.totalOutbox -ne 1 -or $m.outboxPublicada -or
        -not $m.eventoId -or $m.tentativas -ne 0) {
        throw 'Outbox nao esta pendente e unica.'
    }
    $script:contexto['EventoNotificacaoId'] = [string]$m.eventoId
    Salvar-Contexto 'CadastroMongoKafkaValidado'
    Write-Host "Analise concluida, Outbox unica: OK. EventoId: $($m.eventoId)"

    Write-Host "`n===== 11. OUTBOX -> ELASTICMQ ====="
    $publisherVars = @{
        DOTNET_ENVIRONMENT='Development'
        MongoDb__ConnectionString=$localMongo
        MongoDb__DatabaseName=$banco
        Sqs__ServiceUrl='http://127.0.0.1:9324'
        Sqs__QueueUrl=$filaUrl
        Sqs__Region='us-east-1'
        AWS_EC2_METADATA_DISABLED='true'
    }
    $publisherDll = Join-Path $publisherDir `
        'bin\Release\net10.0\AnaliseDocumental.Notificacoes.Worker.dll'
    Iniciar-Servico 'publisher' $publisherDir $publisherDll $publisherVars
    Esperar-Condicao 'Publicacao Outbox no ElasticMQ' {
        $m = Consultar-Mongo
        $fila = Consultar-Fila $filaUrl
        return ($m.outboxPublicada -and $m.tentativas -eq 1 -and
            -not $m.outboxReservada -and $fila.Visiveis -eq 1 -and
            $fila.Invisiveis -eq 0)
    } 30
    Parar-Servico 'publisher'
    Salvar-Contexto 'OutboxPublicadaNoSqs'
    Write-Host 'Outbox publicada, uma mensagem na fila: OK'

    Write-Host "`n===== 12. CONSUMER -> EMAIL SIMULADO ====="
    $consumerVars = @{
        DOTNET_ENVIRONMENT='Development'
        MongoDb__ConnectionString=$localMongo
        MongoDb__DatabaseName=$banco
        Sqs__ServiceUrl='http://127.0.0.1:9324'
        Sqs__QueueUrl=$filaUrl
        Sqs__Region='us-east-1'
        Notificacoes__Consumer__PermitirIntegracaoE2e='true'
        Notificacoes__Consumer__PermitirIntegracaoLocal='false'
        Notificacoes__Consumer__PermitirIntegracaoAws='false'
        Notificacoes__Email__Provedor='Simulado'
        Notificacoes__Email__PermitirEnvioReal='false'
        AWS_EC2_METADATA_DISABLED='true'
    }
    $consumerDll = Join-Path $consumerDir `
        'bin\Release\net10.0\AnaliseDocumental.Notificacoes.Consumer.dll'
    Iniciar-Servico 'consumer' $consumerDir $consumerDll $consumerVars
    Esperar-Condicao 'Notificacao confirmada e SQS vazio' {
        $m = Consultar-Mongo
        $fila = Consultar-Fila $filaUrl
        return ($m.controleEstado -eq 'Concluida' -and
            $m.controleConfirmado -and $m.processado -and
            $m.tipoProcessamento -eq 'EmailSimulado' -and
            $fila.Visiveis -eq 0 -and $fila.Invisiveis -eq 0)
    } 50
    Parar-Servico 'consumer'
    Salvar-Contexto 'NotificacaoSimuladaConcluida'
    Write-Host 'Email simulado e confirmacao SQS: OK'

    Write-Host "`n===== 13. VERIFICADOR 317 ====="
    # O chamador deste arquivo deve liberar temporariamente scripts
    # locais com RemoteSigned (e restaurar sua politica depois).
    & $verificador -ContextPath $contextoPath
    if (-not $?) { throw 'Verificador 317 nao aprovou a execucao.' }

    Write-Host "`n===== FINAL ====="
    Write-Host "Contexto: $contextoPath"
    Write-Host "AnaliseId: $($script:contexto['AnaliseId'])"
    Write-Host "EventoId: $($script:contexto['EventoNotificacaoId'])"
    Write-Host 'ETAPA_318_NOVO_E2E_AUTOMATIZADO_OK'
}
catch {
    Write-Host "`n===== DIAGNOSTICO ====="
    Write-Host "Fase: $($script:contexto['Estado'])"
    Write-Host "Erro: $($_.Exception.Message)"
    Write-Host "ID exclusivo: $id"
    Write-Host "Contexto: $contextoPath"
    Write-Host "Logs: $pasta"
    Write-Host 'Nao repetir a mesma execucao nem excluir os recursos sem diagnostico.'
    throw
}
finally {
    Write-Host "`n===== ENCERRAMENTO ====="
    foreach ($nome in @($script:processos.Keys)) {
        try { Parar-Servico $nome }
        catch { Write-Host "Verificar processo: $nome" }
    }
    $estadoFinal = @(git -C $repo status --porcelain --untracked-files=all)
    Write-Host 'Arquivos Git alterados:'
    $estadoFinal | ForEach-Object { Write-Host $_ }
    Write-Host 'Sem commit, push, AWS real ou envio real de e-mail.'
    Write-Host 'Recursos sinteticos preservados.'
}
