# Project Compliance Intelligence (PCI)

A Nepal-focused infrastructure project compliance and documentation management platform built with **Next.js (App Router + Material UI)**, **ASP.NET Core 8 Web API (C# + EF Core)**, **PostgreSQL 16**, and a **Python Document Intelligence & AI Extraction service (PyMuPDF + Tesseract OCR + OpenAI-compatible LLM)**.

> **Product Scope & Integrity:** PCI is a compliance management assistant, not a legal authority or certified engineering inspection service. AI-extracted requirements always remain in `Pending Human Review` until verified by an authorized human reviewer, and uploaded evidence never auto-approves compliance.

---

## Architecture

- **Frontend (`apps/web`)**: Next.js App Router, React, TypeScript, Material UI, TanStack React Query, React Hook Form + Zod.
- **Core API (`services/api`)**: ASP.NET Core 8 Web API (`PCI.Domain`, `PCI.Application`, `PCI.Infrastructure`, `PCI.Api`), JWT + rotating refresh tokens with replay detection, organization & project RBAC, EF Core tenant query filters, local/S3/R2 object storage, QuestPDF + ClosedXML reports, immutable `AuditLogs`.
- **Document Intelligence (`services/document-intelligence`)**: Python FastAPI service with PyMuPDF (`pymupdf`) native PDF extraction, Tesseract OCR fallback for scanned PDFs, `python-docx` (DOCX), `openpyxl` (XLSX), and OpenAI-compatible LLM requirement extraction with prompt-injection defenses and strict source verification.
- **Database**: PostgreSQL 16 (`pci_db`) with UUID primary keys, EF Core migrations, and `pg_trgm` / `pgcrypto` extensions.

---

## Local Development Setup

### 1. Environment Configuration
Copy `.env.example` to `.env` and set strong secrets (`Jwt__SecretKey`, `InternalAuth__SharedSecret`, and optional `LLM_API_KEY`).

### 2. PostgreSQL Database & EF Core Migrations
Ensure PostgreSQL 16 is running, then apply migrations:
```bash
cd services/api
dotnet tool run dotnet-ef database update --project src/PCI.Infrastructure --startup-project src/PCI.Api
```

### 3. Run Python Document Intelligence Service
```bash
cd services/document-intelligence
.venv/Scripts/python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000
```

### 4. Run ASP.NET Core Web API
```bash
cd services/api
dotnet run --project src/PCI.Api
```
Swagger / OpenAPI documentation is available at `http://localhost:5050/swagger`.

### 5. Run Next.js Frontend
```bash
cd apps/web
npm run dev
```
Open `http://localhost:3000`.

---

## Docker Compose Deployment

```bash
cp .env.example .env
# Edit .env with production secrets and S3/R2/LLM credentials
docker compose up --build -d
```

---

## Automated Tests

- **Backend Unit & PostgreSQL Integration Tests:**
  ```bash
  cd services/api
  dotnet test
  ```
- **Python Document Extraction, OCR, & AI Prompt-Injection Tests:**
  ```bash
  cd services/document-intelligence
  .venv/Scripts/python.exe -m pytest -v
  ```
- **Frontend TypeScript & Production Build Check:**
  ```bash
  cd apps/web
  npm run typecheck && npm run build
  ```
