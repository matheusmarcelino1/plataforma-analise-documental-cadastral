const admin = db.getSiblingDB("admin");
const replicaSet = "rs0";
const hostEsperado = "localhost:27017";

let configuracao;

try {
    configuracao = admin.runCommand({
        replSetGetConfig: 1
    });
}
catch (erro) {
    // MongoDB novo, ainda sem replica set configurado.
    // Mongosh lanca a excecao NotYetInitialized (codigo 94).
    if (erro.code !== 94 &&
        erro.codeName !== "NotYetInitialized") {
        throw erro;
    }

    configuracao = {
        ok: 0,
        code: 94,
        codeName: "NotYetInitialized"
    };
}

if (configuracao.ok === 1) {
    if (configuracao.config._id !== replicaSet) {
        print("ERRO: replica set existente com nome diferente.");
        quit(2);
    }

    const membros = configuracao.config.members.map(
        membro => membro.host
    );

    if (membros.length !== 1 ||
        membros[0] !== hostEsperado) {
        print("ERRO: topologia existente inesperada.");
        print("Nenhuma reconfiguracao automatica sera realizada.");
        quit(3);
    }

    print("Replica set rs0 ja inicializado.");
}
else {
    if (configuracao.code !== 94 &&
        configuracao.codeName !== "NotYetInitialized") {
        print("ERRO: falha inesperada ao consultar configuracao.");
        printjson(configuracao);
        quit(4);
    }

    print("Inicializando replica set rs0...");

    const inicializacao = admin.runCommand({
        replSetInitiate: {
            _id: replicaSet,
            members: [
                {
                    _id: 0,
                    host: hostEsperado
                }
            ]
        }
    });

    if (inicializacao.ok !== 1) {
        print("ERRO: inicializacao falhou.");
        printjson(inicializacao);
        quit(5);
    }

    print("Comando de inicializacao aceito.");
}

for (let tentativa = 0; tentativa < 60; tentativa++) {
    const hello = admin.runCommand({ hello: 1 });

    if (hello.setName === replicaSet &&
        hello.isWritablePrimary === true) {
        print("ReplicaSet=rs0");
        print("Primary=true");
        print("Membro=localhost:27017");
        print("MONGODB_REPLICA_SET_READY");
        quit(0);
    }

    sleep(1000);
}

print("ERRO: replica set nao elegeu um primary.");
quit(6);
