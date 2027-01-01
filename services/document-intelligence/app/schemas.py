from typing import Literal
from pydantic import BaseModel, Field

AllowedCategory = Literal[
    "Quality Assurance",
    "Quality Control",
    "Material Testing",
    "Environmental Compliance",
    "Health and Safety",
    "Documentation",
    "Progress Reporting",
    "Financial and Contractual",
    "Inspection and Approval",
    "Completion and Handover",
]


class ExtractedPage(BaseModel):
    page_number: int
    extraction_method: Literal["NativePdf", "Ocr", "Hybrid", "Docx", "Xlsx"]
    ocr_confidence: float | None = None
    text: str
    layout_metadata: dict | None = None
    warnings: list[str] = Field(default_factory=list)


class TextExtractionRequest(BaseModel):
    document_version_id: str
    file_name: str
    expected_sha256: str
    content_base64: str


class TextExtractionResponse(BaseModel):
    document_version_id: str
    detected_file_type: Literal["Pdf", "ScannedPdf", "Docx", "Xlsx"]
    page_count: int
    ocr_pages_count: int
    pages: list[ExtractedPage]
    warnings: list[str] = Field(default_factory=list)


class PageTextInput(BaseModel):
    page_number: int
    text: str


class AiExtractionRequest(BaseModel):
    document_id: str
    document_version_id: str
    document_title: str
    document_category: str
    pages: list[PageTextInput]
    prompt_version: str = "v1.0.0"
    system_prompt: str | None = None
    llm_base_url: str | None = None
    llm_api_key: str | None = None
    llm_model: str | None = None


class ExtractedRequirementCandidate(BaseModel):
    requirement_title: str = Field(..., min_length=3, max_length=350)
    description: str = Field(..., min_length=3)
    category: AllowedCategory
    responsible_role: str | None = None
    deadline: str | None = None  # ISO date YYYY-MM-DD or null if unknown
    frequency: str | None = None
    evidence_required: list[str] = Field(default_factory=list)
    source_document_id: str
    page_number: int | None = None
    clause_reference: str | None = None
    original_source_text: str | None = None
    is_explicit_obligation: bool = True
    is_ambiguous: bool = False
    ai_interpretation_note: str | None = None
    confidence: float = Field(..., ge=0.0, le=1.0)
    verification_status: Literal["Pending Human Review"] = "Pending Human Review"


class AiExtractionResponse(BaseModel):
    document_id: str
    document_version_id: str
    document_classification: str
    model_used: str
    prompt_version: str
    input_tokens: int = 0
    output_tokens: int = 0
    requirements: list[ExtractedRequirementCandidate] = Field(default_factory=list)
    rejected_candidates_count: int = 0
    warnings: list[str] = Field(default_factory=list)
