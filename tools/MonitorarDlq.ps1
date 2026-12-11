$ErrorActionPreference = "Stop"

$variaveis = @(
    "AWS_ACCESS_KEY_ID",
    "AWS_SECRET_ACCESS_KEY",
    "AWS_SESSION_TOKEN",
    "AWS_DEFAULT_REGION"
)

$anteriores = @{}

foreach ($nome in $variaveis) {
    $anteriores[$nome] =
        [Environment]::GetEnvironmentVariable($nome, "Process")
}

try {
    $env:AWS_ACCESS_KEY_ID = "local"
    $env:AWS_SECRET_ACCESS_KEY = "local"
    $env:AWS_SESSION_TOKEN = ""
    $env:AWS_DEFAULT_REGION = "us-east-1"

    $endpoint = "http://localhost:9324"

    $filas = @(
        "analise-documental-notificacoes-consumo-teste",
        "analise-documental-notificacoes-consumo-teste-dlq"
    )

    foreach ($fila in $filas) {
        $url = "$endpoint/000000000000/$fila"

        $resposta = aws `
            --endpoint-url $endpoint `
            sqs get-queue-attributes `
            --queue-url $url `
            --attribute-names All `
            --output json

        if ($LASTEXITCODE -ne 0) {
            throw "Falha ao consultar: $fila"
        }

        $atributos = ($resposta | ConvertFrom-Json).Attributes

        Write-Host "`n===== $fila ====="
        Write-Host "Disponiveis:" $atributos.ApproximateNumberOfMessages
        Write-Host "Em processamento:" $atributos.ApproximateNumberOfMessagesNotVisible

        if ($fila.EndsWith("-dlq")) {
            if ([int]$atributos.ApproximateNumberOfMessages -gt 0) {
                Write-Host "ATENCAO: Existem mensagens na DLQ." -ForegroundColor Yellow
            }
            else {
                Write-Host "DLQ sem mensagens disponiveis." -ForegroundColor Green
            }
        }
        elseif ($atributos.RedrivePolicy) {
            $politica = $atributos.RedrivePolicy | ConvertFrom-Json

            Write-Host "MaxReceiveCount:" $politica.maxReceiveCount
            Write-Host "Destino:" $politica.deadLetterTargetArn
        }
    }
}
finally {
    foreach ($nome in $variaveis) {
        [Environment]::SetEnvironmentVariable(
            $nome,
            $anteriores[$nome],
            "Process"
        )
    }
}
