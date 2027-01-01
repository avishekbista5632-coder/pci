import io
from docx import Document as DocxDocument
from openpyxl import load_workbook
from app.schemas import ExtractedPage


class OfficeExtractionError(Exception):
    pass


def extract_docx_bytes(raw_bytes: bytes) -> tuple[int, list[ExtractedPage], list[str]]:
    try:
        doc = DocxDocument(io.BytesIO(raw_bytes))
    except Exception as exc:
        raise OfficeExtractionError(f"Invalid or corrupted DOCX file: {exc}") from exc

    lines: list[str] = []
    for para in doc.paragraphs:
        text = para.text.strip()
        if text:
            style = para.style.name if para.style else ""
            if style.startswith("Heading"):
                lines.append(f"[{style}] {text}")
            else:
                lines.append(text)

    for table_idx, table in enumerate(doc.tables, start=1):
        lines.append(f"--- Table {table_idx} ---")
        for row in table.rows:
            cells = [" ".join(c.text.split()) for c in row.cells]
            if any(cells):
                lines.append(" | ".join(cells))

    # Group into ~3000-char logical pages so page/section traceability remains structured
    full_text = "\n".join(lines).strip()
    if not full_text:
        return 1, [ExtractedPage(page_number=1, extraction_method="Docx", text="", warnings=["Empty DOCX content."])], []

    chunks: list[ExtractedPage] = []
    current: list[str] = []
    current_len = 0
    page_num = 1

    for line in lines:
        if current_len + len(line) > 3000 and current:
            chunks.append(
                ExtractedPage(
                    page_number=page_num,
                    extraction_method="Docx",
                    text="\n".join(current),
                    layout_metadata={"logical_section": page_num},
                )
            )
            page_num += 1
            current = [line]
            current_len = len(line)
        else:
            current.append(line)
            current_len += len(line) + 1

    if current:
        chunks.append(
            ExtractedPage(
                page_number=page_num,
                extraction_method="Docx",
                text="\n".join(current),
                layout_metadata={"logical_section": page_num},
            )
        )

    return len(chunks), chunks, []


def extract_xlsx_bytes(raw_bytes: bytes) -> tuple[int, list[ExtractedPage], list[str]]:
    try:
        wb = load_workbook(io.BytesIO(raw_bytes), read_only=True, data_only=True)
    except Exception as exc:
        raise OfficeExtractionError(f"Invalid or corrupted XLSX file: {exc}") from exc

    try:
        pages: list[ExtractedPage] = []
        for idx, sheet_name in enumerate(wb.sheetnames, start=1):
            ws = wb[sheet_name]
            rows_text: list[str] = [f"[Worksheet: {sheet_name}]"]
            row_count = 0
            for row in ws.iter_rows(values_only=True):
                vals = ["" if v is None else str(v).strip() for v in row]
                if any(vals):
                    rows_text.append(" | ".join(vals))
                    row_count += 1
                if row_count >= 2000:
                    rows_text.append("[Truncated at 2000 non-empty rows]")
                    break

            pages.append(
                ExtractedPage(
                    page_number=idx,
                    extraction_method="Xlsx",
                    text="\n".join(rows_text),
                    layout_metadata={"sheet_name": sheet_name, "row_count": row_count},
                )
            )

        if not pages:
            pages.append(ExtractedPage(page_number=1, extraction_method="Xlsx", text="", warnings=["Empty workbook."]))
        return len(pages), pages, []
    finally:
        wb.close()
