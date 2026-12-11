from paddleocr import PaddleOCR

ocr = PaddleOCR(
    lang="pt",
    use_doc_orientation_classify=False,
    use_doc_unwarping=False,
    use_textline_orientation=False
)

resultados = ocr.predict(
    input=r"C:\Projetos\AnaliseDocumental\documento.pdf"
)

for resultado in resultados:
    resultado.print()