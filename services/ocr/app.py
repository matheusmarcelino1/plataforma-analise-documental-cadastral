from pathlib import Path
from tempfile import NamedTemporaryFile

from fastapi import FastAPI, File, HTTPException, UploadFile
from paddleocr import PaddleOCR


app = FastAPI(
    title="Analise Documental OCR",
    version="1.0.0"
)


ocr = PaddleOCR(
    lang="pt",
    use_doc_orientation_classify=False,
    use_doc_unwarping=False,
    use_textline_orientation=False
)


@app.get("/health")
def health():
    return {
        "status": "ok"
    }


@app.post("/ocr")
async def executar_ocr(
    arquivo: UploadFile = File(...)
):
    extensao = Path(
        arquivo.filename or ""
    ).suffix.lower()

    extensoes_permitidas = {
        ".pdf",
        ".png",
        ".jpg",
        ".jpeg"
    }

    if extensao not in extensoes_permitidas:
        raise HTTPException(
            status_code=400,
            detail="Formato de arquivo não suportado."
        )

    conteudo = await arquivo.read()

    if not conteudo:
        raise HTTPException(
            status_code=400,
            detail="Arquivo vazio."
        )

    caminho_temporario = None

    try:
        with NamedTemporaryFile(
            delete=False,
            suffix=extensao
        ) as arquivo_temporario:

            arquivo_temporario.write(
                conteudo
            )

            caminho_temporario = (
                arquivo_temporario.name
            )

        resultados = ocr.predict(
            input=caminho_temporario
        )

        textos = []
        confiancas = []

        for resultado in resultados:
            dados = resultado.json

            if "res" in dados:
                dados = dados["res"]

            rec_texts = dados.get(
                "rec_texts",
                []
            )

            rec_scores = dados.get(
                "rec_scores",
                []
            )

            for texto in rec_texts:
                if texto and texto.strip():
                    textos.append(
                        texto.strip()
                    )

            for score in rec_scores:
                confiancas.append(
                    float(score)
                )

        texto_completo = "\n".join(
            textos
        )

        if not texto_completo:
            raise HTTPException(
                status_code=422,
                detail="Nenhum texto foi identificado no documento."
            )

        confianca_media = 0.0

        if confiancas:
            confianca_media = (
                sum(confiancas)
                / len(confiancas)
                * 100
            )

        return {
            "texto": texto_completo,
            "confiancaMedia": round(
                confianca_media,
                2
            )
        }

    finally:
        if caminho_temporario:
            Path(
                caminho_temporario
            ).unlink(
                missing_ok=True
            )