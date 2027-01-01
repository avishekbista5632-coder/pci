# Project Compliance Intelligence (PCI) — Reconciled System Architecture & Database Schema

Aligned strictly to [pci-master-build-spec.md](../pci-master-build-spec.md).

## 1. System Architecture

```mermaid
flowchart TB
    Browser["Web Browser (Desktop & Mobile)"] -->|"HTTPS"| Web["Next.js App Router (React + TS + Material UI + React Query + RHF + Zod)"]
    Web -->|"HTTPS REST + JWT / HttpOnly Refresh Cookie"| Api["ASP.NET Core 8 Web API (C# + EF Core + FluentValidation)"]

    subgraph DataAndStorage["Persistence & Object Storage"]
        Pg[("PostgreSQL 16 (Multi-Tenant Schema, UUID PKs, AuditLogs)")]
        Obj["Object Storage Abstraction (Local FS Dev / S3 / Cloudflare R2)"]
    end

    Api -->|"EF Core / Npgsql (Tenant-Scoped)"| Pg
    Api -->|"Upload / Presigned or Streamed Download"| Obj

    Api -->|"Internal HTTP + HMAC-SHA256 + Idempotency Key"| DocSvc["Python Document Intelligence & AI Service (FastAPI)"]
    DocSvc -->|"PyMuPDF (PDF) / Tesseract (OCR) / python-docx / openpyxl"| Obj
    DocSvc -->|"OpenAI-Compatible LLM API (Structured JSON, Prompt Versions, Token Tracking)"| Llm["Configured LLM Provider Endpoint"]
    DocSvc -->|"Signed Extraction + AI Candidate Callback / Poll"| Api
```

### Service Boundaries
1. **Frontend (`apps/web` — Next.js App Router, React, TypeScript, Material UI):**
   - Responsive enterprise UI: dark navy sidebar (`#0F172A`), white/light grey surfaces, restrained blue accent, semantic green (`Approved`), amber (`Pending`/`Under Review`), red (`Overdue`/`Rejected`).
   - Navigation: `Dashboard`, `Projects`, `Documents`, `Compliance Register`, `Evidence`, `Deadlines`, `Reports`, `Team`, `Settings`.
   - i18n-ready message dictionary architecture (English default, structured for Nepali localization).
   - Server state via TanStack React Query; forms via React Hook Form + Zod.
2. **Core API (`services/api` — ASP.NET Core 8 Web API, C#, EF Core, FluentValidation):**
   - Single system of record for auth, organizations, projects, document metadata, compliance register, evidence reviews, deadlines, analytics, PDF/Excel report generation, notifications, and audit logs.
   - Enforces org-level & project-level RBAC for the 6 specification roles: `Organization Admin`, `Project Manager`, `Compliance Officer`, `Quality Engineer`, `Site Engineer`, `Viewer`.
   - Enforces human-in-the-loop rule: AI-extracted requirements remain `Pending Human Review` until explicitly approved by an authorized user; uploaded evidence never auto-approves compliance.
3. **Document Processing & AI Extraction Service (`services/document-intelligence` — Python, FastAPI, PyMuPDF, Tesseract OCR, python-docx, openpyxl):**
   - Processes PDF, Scanned PDF, DOCX, and XLSX while preserving page/section coordinates.
   - Runs provider-independent OpenAI-compatible LLM extraction with versioned prompts, strict JSON schema validation, token/cost telemetry, and prompt-injection isolation (untrusted document text wrapped in data delimiters with system-level anti-injection guardrails and post-extraction source-text verification).
4. **Storage Abstraction (`IObjectStorageService`):**
   - Local filesystem implementation for dev; S3 / Cloudflare R2 implementation via AWS SDK S3-compatible client for staging/prod.

## 2. Database Entities (Minimum Spec Set + Security Tables)

All tables use `UUID` primary keys, `CreatedAt` and `UpdatedAt` timestamps, explicit FK constraints, and `OrganizationId` tenant scoping where applicable:

- **Identity & Tenancy:** `Organizations`, `Users`, `OrganizationMembers`, `RefreshTokens`, `PasswordResetTokens`
- **Projects:** `Projects` (road/bridge/hydropower/irrigation/building/other, Nepal contract metadata), `ProjectMembers`
- **Documents & Processing:** `Documents`, `DocumentVersions` (SHA-256 hash, duplicate detection, storage key, soft delete), `ExtractionJobs` (status, retries, idempotency key), `DocumentExtractions` (page-by-page extracted text, OCR flag, confidence, metadata)
- **AI Governance:** `AIModelConfigurations` (provider endpoint, model ID, pricing metadata), `PromptVersions` (version tag, system prompt hash, schema version)
- **Compliance & Traceability:** `Requirements` (10 categories, source `DocumentVersionId`, `PageNumber`, `ClauseReference`, `SourceExcerpt`, `ConfidenceScore`, `IsHumanApproved`, `IsAmbiguous`, `AiInterpretationNote`, register status), `RequirementAssignments`, `RequirementComments`
- **Evidence & Reviews:** `Evidence` (`RequirementId`, `DocumentVersionId`, `EvidenceType`, `ReviewStatus`), `EvidenceReviews` (`ReviewerId`, `Decision`, `Comments`, `ReviewedAt`)
- **Monitoring & Audit:** `Notifications` (deadline reminders, overdue alerts), `AuditLogs` (immutable append-only log)

## 3. Phased Implementation Plan (Spec Section 10)
1. **Phase 1:** Monorepo & toolchain setup, Auth (JWT + refresh rotation + password reset), Organizations, Projects, EF Core PostgreSQL migrations, initial tests.
2. **Phase 2:** Document upload, integrity/duplicate checks, S3/R2/local object storage, Python extraction service (PDF via PyMuPDF, Scanned PDF via Tesseract OCR, DOCX, XLSX), background job processing & retries.
3. **Phase 3:** AI requirement extraction (OpenAI-compatible endpoint, prompt versioning, JSON validation, token/cost tracking, prompt-injection defense), human review workflow, source traceability.
4. **Phase 4:** Compliance register, assignments, comments, evidence submission & human review workflow.
5. **Phase 5:** Deadline monitoring & reminders, compliance analytics dashboard (transparent formula), PDF & Excel reports (all 7 report types), audit history.
6. **Phase 6:** Comprehensive security & integration testing, full Docker Compose stack, seed demo data (clearly labeled), README, API docs, deployment guide.
