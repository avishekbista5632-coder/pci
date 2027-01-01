
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    host: str = "127.0.0.1"
    port: int = 8000

    internal_hmac_secret: str = "DEV_ONLY_INTERNAL_HMAC_SECRET_KEY_654321"

    tesseract_cmd: str = "tesseract"
    ocr_dpi: int = 300
    max_pdf_pages: int = 500
    max_render_pixels: int = 25_000_000
    min_native_chars_per_page: int = 30

    # Gemini API configuration
    llm_base_url: str = (
        "https://generativelanguage.googleapis.com/v1beta/openai/"
    )
    llm_api_key: str = ""
    llm_model: str = "gemini-3.1-flash-lite"
    llm_fallback_models: str = "gemini-3.5-flash-lite"
    llm_timeout_seconds: int = 90
    llm_max_retries: int = 2

    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )


settings = Settings()
