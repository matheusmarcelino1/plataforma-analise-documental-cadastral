$ErrorActionPreference = "Stop"

$js = @"
const banco = db.getSiblingDB("analise_documental_consumo_teste");
const colecao = banco.controle_envio_notificacoes_teste;

const agora = new Date();

const filtro = {
    Estado: "EnvioIniciado",
    `$or: [
        { "Conciliacao.Situacao": "Pendente" },
        {
            ReservaExpiraEmUtc: { `$lte: agora },
            "Conciliacao.Situacao": { `$exists: false }
        }
    ]
};

const eventos = colecao
    .find(filtro)
    .sort({ ReservaExpiraEmUtc: 1 })
    .toArray()
    .map(doc => ({
        EventoId: doc._id,
        AnaliseId: doc.AnaliseId,
        Estado: doc.Estado,
        SituacaoConciliacao:
            doc.Conciliacao?.Situacao ?? "NaoRegistrada",
        Origem: doc.Conciliacao?.Origem ?? null,
        Motivo: doc.Conciliacao?.Motivo ?? null,
        InicioEnvioUtc: doc.InicioEnvioUtc ?? null,
        ReservaExpiraEmUtc: doc.ReservaExpiraEmUtc,
        DetectadaEmUtc:
            doc.Conciliacao?.DetectadaEmUtc ?? null
    }));

print(JSON.stringify({
    TotalPendencias: eventos.length,
    Eventos: eventos
}, null, 2));
"@

$js.Replace("`r", " ").Replace("`n", " ") |
    docker exec -i analise-documental-mongodb mongosh --quiet

if ($LASTEXITCODE -ne 0) {
    throw "Falha ao consultar as pendencias no MongoDB."
}
