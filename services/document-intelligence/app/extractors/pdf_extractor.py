import io
import os
import pymupdf
import pytesseract
from PIL import Image
from app.config import settings
from app.schemas import ExtractedPage

if settings.tesseract_cmd and os.path.exists(settings.tesseract_cmd):
    pytesseract.pytesseract.tesseract_cmd = settings.tesseract_cmd


class PdfExtractionError(Exception):
    pass


def _ocr_page_image(page: pymupdf.Page, dpi: int) -> tuple[str, float | None, list[str]]:
    warnings: list[str] = []
    # Clamp zoom so oversized media boxes cannot trigger memory exhaustion
    zoom = dpi / 72.0
    rect = page.rect
    est_pixels = (rect.width * zoom) * (rect.height * zoom)
    if est_pixels > settings.max_render_pixels:
        scale = (settings.max_render_pixels / max(est_pixels, 1.0)) ** 0.5
        zoom *= scale
        warnings.append(f"Page {page.number + 1} raster DPI scaled down to prevent oversized image allocation.")

    pix = page.get_pixmap(matrix=pymupdf.Matrix(zoom, zoom), alpha=False)
    img = Image.open(io.BytesIO(pix.tobytes("png")))

    try:
        data = pytesseract.image_to_data(img, output_type=pytesseract.Output.DICT)
        words: list[str] = []
        confs: list[float] = []
        for txt, conf in zip(data.get("text", []), data.get("conf", [])):
            cleaned = (txt or "").strip()
            if cleaned:
                words.append(cleaned)
            try:
                c_val = float(conf)
                if c_val >= 0:
                    confs.append(c_val / 100.0)
            except (TypeError, ValueError):
                continue

        text = pytesseract.image_to_string(img).strip()
        if not text and words:
            text = " ".join(words)
        mean_conf = round(sum(confs) / len(confs), 4) if confs else None
        return text, mean_conf, warnings
    except Exception as exc:
        raise PdfExtractionError(f"Tesseract OCR failed on page {page.number + 1}: {exc}") from exc


def extract_pdf_bytes(raw_bytes: bytes) -> tuple[str, int, int, list[ExtractedPage], list[str]]:
    """Extract text page-by-page using PyMuPDF, falling back to Tesseract OCR when needed."""
    doc_warnings: list[str] = []
    try:
        doc = pymupdf.open(stream=raw_bytes, filetype="pdf")
    except Exception as exc:
        raise PdfExtractionError(f"Invalid or corrupted PDF file: {exc}") from exc

    try:
        page_count = len(doc)
        if page_count == 0:
            raise PdfExtractionError("PDF contains zero pages.")
        if page_count > settings.max_pdf_pages:
            raise PdfExtractionError(
                f"PDF page count ({page_count}) exceeds configured limit ({settings.max_pdf_pages})."
            )

        pages: list[ExtractedPage] = []
        ocr_pages_count = 0

        for idx in range(page_count):
            page = doc[idx]
            page_num = idx + 1
            page_warnings: list[str] = []

            native_text = (page.get_text("text") or "").strip()
            blocks_raw = page.get_text("blocks") or []
            block_boxes = [
                {
                    "x0": round(b[0], 2),
                    "y0": round(b[1], 2),
                    "x1": round(b[2], 2),
                    "y1": round(b[3], 2),
                }
                for b in blocks_raw[:200]
                if len(b) >= 5 and isinstance(b[4], str) and b[4].strip()
            ]

            non_ws_len = len("".join(native_text.split()))
            has_images = len(page.get_images(full=False)) > 0

            if non_ws_len >= settings.min_native_chars_per_page:
                pages.append(
                    ExtractedPage(
                        page_number=page_num,
                        extraction_method="NativePdf",
                        ocr_confidence=None,
                        text=native_text,
                        layout_metadata={
                            "width": round(page.rect.width, 2),
                            "height": round(page.rect.height, 2),
                            "block_count": len(block_boxes),
                            "blocks": block_boxes[:50],
                        },
                        warnings=page_warnings,
                    )
                )
            else:
                # Sparse native text -> attempt OCR
                try:
                    ocr_text, mean_conf, ocr_warns = _ocr_page_image(page, settings.ocr_dpi)
                    page_warnings.extend(ocr_warns)
                    ocr_pages_count += 1
                    combined_text = ocr_text if not native_text else f"{native_text}\n{ocr_text}".strip()
                    method = "Hybrid" if native_text and ocr_text else "Ocr"
                    pages.append(
                        ExtractedPage(
                            page_number=page_num,
                            extraction_method=method,
                            ocr_confidence=mean_conf,
                            text=combined_text,
                            layout_metadata={
                                "width": round(page.rect.width, 2),
                                "height": round(page.rect.height, 2),
                                "has_images": has_images,
                                "ocr_dpi": settings.ocr_dpi,
                            },
                            warnings=page_warnings,
                        )
                    )
                except PdfExtractionError as exc:
                    # Record partial OCR failure cleanly without losing native pages
                    page_warnings.append(str(exc))
                    doc_warnings.append(str(exc))
                    pages.append(
                        ExtractedPage(
                            page_number=page_num,
                            extraction_method="Ocr",
                            ocr_confidence=0.0,
                            text=native_text,
                            layout_metadata={"ocr_failed": True},
                            warnings=page_warnings,
                        )
                    )

        detected_type = "ScannedPdf" if ocr_pages_count == page_count else "Pdf"
        return detected_type, page_count, ocr_pages_count, pages, doc_warnings
    finally:
        doc.close()
