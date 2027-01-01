import base64
import hashlib
import os
import pytesseract
from fastapi import Depends, FastAPI, HTTPException
from app.ai_extractor import LlmProviderError, run_ai_extraction
from app.config import settings
from app.extractors.office_extractor import (
    OfficeExtractionError,
    extract_docx_bytes,
    extract_xlsx_bytes,
)
from app.extractors.pdf_extractor import PdfExtractionError, extract_pdf_bytes
from app.schemas import (
    AiExtractionRequest,
    AiExtractionResponse,
    TextExtractionRequest,
    TextExtractionResponse,
)
from app.security import verify_internal_hmac

app = FastAPI(
    title="PCI Document Intelligence Service",
    version="0.1.0",
    docs_url="/docs",
)


@app.get("/health")
async def health():
    tesseract_ok = False
    try:
        if settings.tesseract_cmd and os.path.exists(settings.tesseract_cmd):
            pytesseract.pytesseract.tesseract_cmd = settings.tesseract_cmd
        _ = pytesseract.get_tesseract_version()
        tesseract_ok = True
    except Exception:
        tesseract_ok = False

    return {
        "status": "Healthy" if tesseract_ok else "Degraded",
        "tesseractAvailable": tesseract_ok,
        "llmConfigured": bool(settings.llm_api_key),
    }


@app.post(
    "/v1/extract/text",
    response_model=TextExtractionResponse,
    dependencies=[Depends(verify_internal_hmac)],
)
async def extract_text(payload: TextExtractionRequest):
    try:
        raw_bytes = base64.b64decode(payload.content_base64, validate=True)
    except Exception as exc:
        raise HTTPException(status_code=400, detail="Invalid base64 document payload.") from exc

    actual_sha = hashlib.sha256(raw_bytes).hexdigest()
    if actual_sha.lower() != payload.expected_sha256.lower():
        raise HTTPException(status_code=400, detail="File SHA-256 integrity mismatch.")

    ext = os.path.splitext(payload.file_name)[1].lower()
    if ext == ".pdf":
        if not raw_bytes.startswith(b"%PDF-"):
            raise HTTPException(status_code=400, detail="File signature is not a valid PDF.")
        try:
            detected_type, page_count, ocr_count, pages, warnings = extract_pdf_bytes(raw_bytes)
        except PdfExtractionError as exc:
            raise HTTPException(status_code=422, detail=str(exc)) from exc
    elif ext == ".docx":
        if not raw_bytes.startswith(b"PK\x03\x04"):
            raise HTTPException(status_code=400, detail="File signature is not a valid DOCX archive.")
        try:
            page_count, pages, warnings = extract_docx_bytes(raw_bytes)
            detected_type = "Docx"
            ocr_count = 0
        except OfficeExtractionError as exc:
            raise HTTPException(status_code=422, detail=str(exc)) from exc
    elif ext == ".xlsx":
        if not raw_bytes.startswith(b"PK\x03\x04"):
            raise HTTPException(status_code=400, detail="File signature is not a valid XLSX archive.")
        try:
            page_count, pages, warnings = extract_xlsx_bytes(raw_bytes)
            detected_type = "Xlsx"
            ocr_count = 0
        except OfficeExtractionError as exc:
            raise HTTPException(status_code=422, detail=str(exc)) from exc
    else:
        raise HTTPException(status_code=400, detail=f"Unsupported file extension '{ext}'.")

    return TextExtractionResponse(
        document_version_id=payload.document_version_id,
        detected_file_type=detected_type,  # type: ignore[arg-type]
        page_count=page_count,
        ocr_pages_count=ocr_count,
        pages=pages,
        warnings=warnings,
    )


@app.post(
    "/v1/extract/requirements",
    response_model=AiExtractionResponse,
    dependencies=[Depends(verify_internal_hmac)],
)
async def extract_requirements(payload: AiExtractionRequest):
    try:
        return await run_ai_extraction(payload)
    except LlmProviderError as exc:
        raise HTTPException(status_code=exc.status_code, detail=exc.detail) from exc
    except RuntimeError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    except ValueError as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc
