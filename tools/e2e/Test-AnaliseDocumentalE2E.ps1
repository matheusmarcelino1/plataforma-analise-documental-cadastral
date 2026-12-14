param(
    [Parameter(Mandatory = $true)]
    [string]$ContextPath
)

$ErrorActionPreference = "Stop"

function Codigos([string]$valor) {
    return (
        @($valor.ToCharArray() | ForEach-Object {
            [int]$_
        }) -join ","
    )
}

function Verificar(
    [bool]$condicao,
    [string]$descricao
) {
    if (-not $condicao) {
        throw "FALHA: $descricao"
    }

    Write-Host "OK: $descricao"
}

function Consultar-Mongo(
    [string]$banco,
    [string]$analiseId,
    [string]$eventoId
) {
    $js = @(
        'const banco = String.fromCharCode(__BANCO__);'
        'const analise = String.fromCharCode(__ANALISE__);'
        'const evento = String.fromCharCode(__EVENTO__);'
        'const d = db.getSiblingDB(banco);'
        'const ca = d.getCollection(String.fromCharCode(__COL_ANALISE__));'
        'const co = d.getCollection(String.fromCharCode(__COL_OUTBOX__));'
        'const cc = d.getCollection(String.fromCharCode(__COL_CONTROLE__));'
        'const cp = d.getCollection(String.fromCharCode(__COL_PROCESSADAS__));'
        'const aa = ca.find({}).limit(2).toArray();'
        'const oo = co.find({}).limit(2).toArray();'
        'const a = aa.length === 1 ? aa[0] : null;'
        'const o = oo.length === 1 ? oo[0] : null;'
        'const c = cc.findOne({_id: evento});'
        'const p = cp.findOne({_id: evento});'
        'let msg = null;'
        'try { if(o) msg = JSON.parse(o.MensagemJson); } catch(e) {}'
        'const r = a ? a.ResultadoAnalise : null;'
        'const resultado = {'
        'analises: aa.length,'
        'status: a ? Number(a.Status) : null,'
        'temOcr: Boolean(a && a.TextoExtraido && String(a.TextoExtraido).trim().length > 0),'
        'temResultado: Boolean(r),'
        'nomeCompativel: r ? r.NomeCompativel : null,'
        'cpfCompativel: r ? r.CpfCompativel : null,'
        'eventosOutbox: oo.length,'
        'outboxPublicada: Boolean(o && o.DataPublicacaoUtc),'
        'outboxTentativas: o ? o.Tentativas : null,'
        'outboxSemReserva: Boolean(o && o.TokenReserva == null && o.ReservadoAteUtc == null),'
        'outboxCorrelacionada: Boolean(msg && String(msg.analiseId).toLowerCase() === analise.toLowerCase() && String(msg.eventoId).toLowerCase() === evento.toLowerCase()),'
        'controleExiste: Boolean(c),'
        'controleEstado: c ? String(c.Estado) : null,'
        'controleConfirmado: Boolean(c && c.ConfirmadoEmUtc),'
        'controleCorrelacionado: Boolean(c && String(c.AnaliseId) === analise),'
        'processamentoExiste: Boolean(p),'
        'processamentoTipo: p ? String(p.TipoProcessamento) : null,'
        'processamentoCorrelacionado: Boolean(p && String(p.AnaliseId) === analise)'
        '};'
        'print(String.fromCharCode(65,68,51,49,55,95,74,83,79,78,61) + JSON.stringify(resultado));'
    ) -join "`n"

    $substituicoes = @{
        "__BANCO__" = Codigos $banco
        "__ANALISE__" = Codigos $analiseId
        "__EVENTO__" = Codigos $eventoId
        "__COL_ANALISE__" = Codigos "analises_documentais"
        "__COL_OUTBOX__" = Codigos "outbox_notificacoes"
        "__COL_CONTROLE__" = Codigos "controle_envio_notificacoes_teste"
        "__COL_PROCESSADAS__" = Codigos "notificacoes_processadas_teste"
    }

    foreach ($chave in $substituicoes.Keys) {
        $js = $js.Replace($chave, $substituicoes[$chave])
    }

    $saida = @(
        docker exec analise-documental-mongodb `
            mongosh --quiet --eval $js
    )

    if ($LASTEXITCODE -ne 0) {
        throw "Falha na consulta MongoDB."
    }

    $linha = $saida |
        Where-Object { $_ -like "AD317_JSON=*" } |
        Select-Object -Last 1

    if (-not $linha) {
        throw "Resumo MongoDB nao retornado."
    }

    return (
        $linha.Substring("AD317_JSON=".Length) |
        ConvertFrom-Json
    )
}

function Consultar-Fila([string]$url) {
    $resposta = Invoke-WebRequest `
        -Uri $url `
        -Method Post `
        -Body (
            "Action=GetQueueAttributes" +
            "&AttributeName.1=ApproximateNumberOfMessages" +
            "&AttributeName.2=ApproximateNumberOfMessagesNotVisible" +
            "&Version=2012-11-05"
        ) `
        -ContentType "application/x-www-form-urlencoded" `
        -UseBasicParsing `
        -TimeoutSec 15

    if ($resposta.StatusCode -ne 200) {
        throw "ElasticMQ retornou HTTP inesperado."
    }

    [xml]$xml = $resposta.Content
    $valores = @{}

    foreach ($a in @(
        $xml.SelectNodes("//*[local-name()='Attribute']")
    )) {
        $n = $a.SelectSingleNode("./*[local-name()='Name']")
        $v = $a.SelectSingleNode("./*[local-name()='Value']")

        if ($null -ne $n -and $null -ne $v) {
            $valores[$n.InnerText] = $v.InnerText
        }
    }

    $visiveis = "ApproximateNumberOfMessages"
    $invisiveis = "ApproximateNumberOfMessagesNotVisible"

    if (-not $valores.ContainsKey($visiveis) -or
        -not $valores.ContainsKey($invisiveis)) {
        throw "Atributos SQS incompletos."
    }

    return [pscustomobject]@{
        Visiveis = [int]$valores[$visiveis]
        Invisiveis = [int]$valores[$invisiveis]
    }
}

Write-Host "`n===== VERIFICADOR E2E ====="
Write-Host "EXECUCAO SOMENTE LEITURA"

Write-Host "`n===== 1. VALIDANDO CONTEXTO ====="

if (-not (Test-Path -LiteralPath $ContextPath)) {
    throw "Arquivo de contexto nao encontrado."
}

$c = Get-Content -LiteralPath $ContextPath -Raw |
    ConvertFrom-Json

$id = [string]$c.Identificador

Verificar `
    ($id -cmatch '^[0-9a-f]{12}$') `
    "Identificador E2E valido"

$banco = "analise_documental_e2e_$id"
$topico = "ad-e2e-documentos-$id"
$grupo = "ad-e2e-worker-$id"
$bucket = "ad-e2e-$id"

Verificar `
    ($c.Banco -ceq $banco) `
    "Banco MongoDB exclusivo"

Verificar `
    ($c.Topico -ceq $topico) `
    "Topico Kafka exclusivo"

Verificar `
    ($c.Bucket -ceq $bucket) `
    "Bucket MinIO exclusivo"

Verificar `
    ($c.WorkerGroupId -ceq $grupo) `
    "Consumer group exclusivo"

Verificar `
    ($c.Estado -eq "NotificacaoSimuladaConcluida") `
    "Contexto marcado como concluido"

$analiseId = [string]$c.AnaliseId
$eventoId = [string]$c.EventoNotificacaoId

$guidAnalise = [Guid]::Empty
$guidEvento = [Guid]::Empty

Verificar `
    ([Guid]::TryParse($analiseId, [ref]$guidAnalise) -and
     $guidAnalise -ne [Guid]::Empty) `
    "AnaliseId valido"

Verificar `
    ([Guid]::TryParse($eventoId, [ref]$guidEvento) -and
     $guidEvento -ne [Guid]::Empty) `
    "EventoId valido"

$filaNome = [string]$c.FilaSqsNome
$filaUrl = [string]$c.FilaSqsUrl

Verificar `
    ($filaNome -cmatch (
        '^ad-e2e-notificacoes-' +
        [regex]::Escape($id) +
        '-[0-9a-f]{8}$'
    )) `
    "Nome da fila exclusivo"

$uri = $null

Verificar `
    ([Uri]::TryCreate(
        $filaUrl,
        [UriKind]::Absolute,
        [ref]$uri
    )) `
    "URL da fila valida"

Verificar `
    ($uri.Scheme -eq "http" -and
     $uri.Host -in @("localhost", "127.0.0.1") -and
     $uri.Port -eq 9324 -and
     $uri.AbsolutePath -ceq "/000000000000/$filaNome" -and
     $uri.Query -eq "" -and
     $uri.Fragment -eq "" -and
     $uri.UserInfo -eq "") `
    "Fila aponta somente para ElasticMQ local"

Write-Host "`n===== 2. VALIDANDO MONGODB ====="

$m = Consultar-Mongo $banco $analiseId $eventoId

Verificar ($m.analises -eq 1) `
    "Uma analise cadastrada"

Verificar ($m.status -eq 3) `
    "Analise concluida"

Verificar ($m.temOcr -eq $true) `
    "Texto OCR persistido"

Verificar ($m.temResultado -eq $true) `
    "Resultado da IA persistido"

Verificar ($m.nomeCompativel -eq $true) `
    "Nome ficticio compativel"

Verificar ($m.cpfCompativel -eq $true) `
    "CPF ficticio compativel"

Write-Host "`n===== 3. VALIDANDO OUTBOX ====="

Verificar ($m.eventosOutbox -eq 1) `
    "Exatamente um evento Outbox"

Verificar ($m.outboxCorrelacionada -eq $true) `
    "Evento correlacionado com a analise"

Verificar ($m.outboxPublicada -eq $true) `
    "Outbox publicada"

Verificar ($m.outboxTentativas -eq 1) `
    "Uma tentativa de publicacao"

Verificar ($m.outboxSemReserva -eq $true) `
    "Reserva da Outbox liberada"

Write-Host "`n===== 4. VALIDANDO NOTIFICACAO ====="

Verificar ($m.controleExiste -eq $true) `
    "Controle de notificacao registrado"

Verificar ($m.controleEstado -eq "Concluida") `
    "Envio simulado concluido"

Verificar ($m.controleConfirmado -eq $true) `
    "Confirmacao persistida"

Verificar ($m.controleCorrelacionado -eq $true) `
    "Controle correlacionado com a analise"

Verificar ($m.processamentoExiste -eq $true) `
    "Registro de processamento presente"

Verificar ($m.processamentoTipo -eq "EmailSimulado") `
    "Provedor simulado confirmado"

Verificar ($m.processamentoCorrelacionado -eq $true) `
    "Processamento correlacionado com a analise"

Write-Host "`n===== 5. VALIDANDO KAFKA ====="

$offsets = @(
    docker exec analise-documental-kafka `
        /opt/kafka/bin/kafka-consumer-groups.sh `
        --bootstrap-server localhost:9092 `
        --describe `
        --group $grupo
)

if ($LASTEXITCODE -ne 0) {
    throw "Falha ao consultar consumer group Kafka."
}

$linha = $offsets |
    Where-Object {
        $_ -match (
            '^\s*' +
            [regex]::Escape($grupo) +
            '\s+' +
            [regex]::Escape($topico) +
            '\s+'
        )
    } |
    Select-Object -First 1

Verificar `
    (-not [string]::IsNullOrWhiteSpace($linha)) `
    "Particao Kafka localizada"

$partes = $linha.Trim() -split '\s+'

Verificar ($partes.Count -ge 6) `
    "Estrutura de offsets valida"

$offset = 0L
$fim = 0L
$lag = 0L

Verificar `
    ([long]::TryParse($partes[3], [ref]$offset) -and
     [long]::TryParse($partes[4], [ref]$fim) -and
     [long]::TryParse($partes[5], [ref]$lag)) `
    "Offsets Kafka numericos"

Verificar `
    ($offset -eq 1 -and $fim -eq 1 -and $lag -eq 0) `
    "Evento Kafka confirmado sem pendencias"

Write-Host "`n===== 6. VALIDANDO ELASTICMQ ====="

$fila = Consultar-Fila $filaUrl

Verificar `
    ($fila.Visiveis -eq 0 -and
     $fila.Invisiveis -eq 0) `
    "Fila SQS local sem mensagens pendentes"

Write-Host "`n===== RESULTADO ====="
Write-Host "AnaliseId:" $analiseId
Write-Host "EventoId:" $eventoId
Write-Host "MongoDB: OK"
Write-Host "Kafka: OK"
Write-Host "Outbox: OK"
Write-Host "Notificacao simulada: OK"
Write-Host "ElasticMQ: OK"

Write-Host "`nE2E_ASSERTIONS_APROVADAS"
Write-Host "Nenhum dado alterado."