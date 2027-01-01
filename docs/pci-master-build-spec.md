# MASTER BUILD PROMPT: PROJECT COMPLIANCE INTELLIGENCE

## 1. YOUR ROLE

Act as a principal software architect, senior full-stack engineer, AI engineer, product designer and infrastructure domain analyst.

Build a production-oriented MVP called Project Compliance Intelligence (PCI).

This is a Nepal-focused infrastructure project compliance and documentation management platform.

Do not build a generic chatbot, generic document management system, or basic CRUD application.

The objective is to help infrastructure contractors and project consultants understand contractual obligations, extract compliance requirements, organize supporting evidence, monitor deadlines and identify missing documentation.

The application must be usable by actual construction project teams.

## 2. BUSINESS PROBLEM

Infrastructure projects involve large amounts of contractual and technical documentation.

Examples include:
- Contract agreements.
- Tender documents.
- Technical specifications.
- Quality Assurance Plans.
- Inspection and Test Plans.
- Material laboratory test reports.
- Environmental Management Plans.
- Health and Safety Plans.
- Progress reports.
- Site inspection reports.
- Measurement books.
- Variation orders.
- Completion certificates.
- Operation and Maintenance manuals.

Project teams often use spreadsheets, paper registers, email and shared folders to track these documents.

Build a platform that converts unstructured project documentation into an actionable, traceable compliance management system.

## 3. CORE PRODUCT WORKFLOW

1. User creates an organization.
2. User creates an infrastructure project.
3. User uploads contract and tender documents.
4. System extracts document text and page information.
5. AI identifies potential contractual obligations.
6. System generates structured compliance requirements.
7. User reviews and approves extracted requirements.
8. System creates a compliance register.
9. Project members upload supporting evidence.
10. System associates evidence with relevant requirements.
11. Dashboard identifies missing, pending, approved and expired evidence.
12. User generates compliance reports.

Every extracted requirement must retain its source document, page number and clause reference wherever available.
Never fabricate contract requirements, clause numbers, deadlines or legal obligations.

## 4. TECHNOLOGY STACK

- **Frontend:** Next.js (App Router), React, TypeScript, Material UI, responsive desktop & mobile interface, React Query (or equivalent), React Hook Form, Zod validation.
- **Backend:** ASP.NET Core Web API, C#, Entity Framework Core, REST API architecture, JWT authentication with secure refresh-token handling, role-based authorization, FluentValidation.
- **Database:** PostgreSQL.
- **Document processing:** Python document-processing service, PyMuPDF for PDF extraction, Tesseract OCR for scanned documents, DOCX, PDF and XLSX support, preserve document page numbers and extraction metadata.
- **AI:** Provider-independent LLM integration, configurable OpenAI-compatible API endpoints, structured JSON outputs, prompt versioning, AI extraction separate from business validation logic.
- **Storage:** S3-compatible object storage, local development storage, Cloudflare R2 compatibility.
- **Deployment:** Docker, Docker Compose, environment-based configuration. Never hardcode API keys or secrets.

## 5. APPLICATION MODULES

### Module A: Authentication and Organizations
- Registration, Login, Logout, Organization creation, Organization membership, Password reset workflow, User profile, Role-based access.
- Roles: `Organization Admin`, `Project Manager`, `Compliance Officer`, `Quality Engineer`, `Site Engineer`, `Viewer`.
- Users must only access authorized organizations and projects.

### Module B: Project Management
- Fields: Project name, Project code, Client or employer, Contractor, Consultant, Project location, Project type (`Road`, `Bridge`, `Hydropower`, `Irrigation`, `Building`, `Other infrastructure`), Contract number, Contract value, Start date, Completion date, Project status.

### Module C: Document Management
- Upload: PDF, DOCX, XLSX, Scanned PDF.
- Features: Document categories, Version management, Document preview, Download, Upload history, Processing status, File integrity validation, Duplicate file detection, Document access permissions.
- Required metadata: Unique identifier, Organization ID, Project ID, Document name, Document category, Version, Uploaded by, Upload timestamp, File hash, Processing status.
- Never execute uploaded files.

### Module D: Document Intelligence
- Extract: Document metadata, Contract clauses, Technical specifications, Submission requirements, Deadlines, Responsible parties, Required evidence, Inspection requirements, Quality control obligations, Reporting obligations, Approval requirements.
- Categories (10): `Quality Assurance`, `Quality Control`, `Material Testing`, `Environmental Compliance`, `Health and Safety`, `Documentation`, `Progress Reporting`, `Financial and Contractual`, `Inspection and Approval`, `Completion and Handover`.
- Rules: Do not invent missing information; use `null` for unknown deadlines; preserve original source text; distinguish explicit obligations from AI interpretations; flag ambiguous requirements; require human approval before a requirement becomes active; provide extraction confidence score; store AI model and prompt version used.

### Module E: Compliance Register
- Searchable, filterable compliance register (`Requirement ID`, `Requirement title`, `Category`, `Source document`, `Source page`, `Clause reference`, `Responsible person`, `Due date`, `Evidence status`, `Review status`, `Last updated`).
- Status values: `Not Started`, `In Progress`, `Submitted`, `Under Review`, `Approved`, `Rejected`, `Overdue`, `Not Applicable`.
- Allow users to: edit requirements, assign owners, set deadlines, add comments, attach supporting documents, change statuses, maintain full audit trail. Only authorized users can approve evidence or mark requirements complete.

### Module F: Evidence Management
- Upload evidence against individual compliance requirements (lab test results, inspection photos, approved plans, signed reports, certificates, correspondence).
- Metadata: Requirement ID, Evidence type, Document ID, Submitted by, Submission date, Review status, Reviewer, Review comments.
- Multiple evidence documents per requirement; human reviewer approval required.

### Module G: Deadline Monitoring
- Upcoming deadlines, overdue requirements, repeated submission requirements, reminder notifications, assignment tracking, project-level deadline calendar, configurable reminder intervals. Do not invent deadlines from ambiguous contract language.

### Module H: Compliance Analytics
- Dashboard: Total requirements, Approved requirements, Pending evidence, Rejected evidence, Overdue requirements, Requirements awaiting review, Compliance completion percentage (transparent formula: `Approved applicable requirements / Total applicable approved requirements × 100`), Category-wise compliance, Upcoming deadlines, Project-wise comparison. Never represent AI confidence score as compliance score.

### Module I: Reporting
- Downloadable PDF and Excel reports: (1) Project compliance summary, (2) Outstanding requirements, (3) Overdue requirements, (4) Evidence submission report, (5) Quality documentation report, (6) Requirement source traceability report, (7) Audit history. Every report includes generation date, project identity, and report scope.

## 6. DATABASE DESIGN
Normalized PostgreSQL tables (minimum): `Organizations`, `Users`, `OrganizationMembers`, `Projects`, `ProjectMembers`, `Documents`, `DocumentVersions`, `DocumentExtractions`, `ExtractionJobs`, `Requirements`, `RequirementAssignments`, `Evidence`, `EvidenceReviews`, `RequirementComments`, `Notifications`, `AuditLogs`, `AIModelConfigurations`, `PromptVersions`.
UUID PKs, FK constraints, indexes, `CreatedAt` & `UpdatedAt`, organization-level isolation, soft deletion where appropriate, transactions for related record updates.

## 7. USER INTERFACE
Enterprise SaaS UI: white/light grey surfaces, dark navy sidebar, restrained blue accent, green approved, amber pending, red overdue, clear typography, responsive design.
Main nav: `Dashboard`, `Projects`, `Documents`, `Compliance Register`, `Evidence`, `Deadlines`, `Reports`, `Team`, `Settings`.
17 required pages: Login, Organization setup, Project listing, Project dashboard, Project creation, Document upload, Document processing status, Document viewer, Extracted requirements review, Compliance register, Requirement details, Evidence submission, Evidence review, Deadline calendar, Reports, User management, Organization settings.
Realistic empty/loading/validation/error states; clearly label seeded sample data.

## 8. AI ARCHITECTURE
Separate service pipeline: `Upload → File validation → Text extraction → OCR if necessary → Document classification → Requirement extraction → Structured JSON validation → Source verification → Human review → Compliance register`.
Background processing for large documents, retries, processing status, failed extraction recovery, duplicate job prevention, extraction versioning, token and cost tracking. Not a chatbot.

## 9. SECURITY AND RELIABILITY
Organization-level authorization, project-level access control, secure document download, file type/size validation, malware scanning integration point, API rate limiting, input validation, audit logging, secure password hashing, refresh-token rotation, env-var secrets, DB backups, structured logging. Treat all uploaded documents as untrusted data (prompt-injection defense).

## 10. DEVELOPMENT STRATEGY (PHASES 1–6)
- Phase 1: Project setup, Authentication, Organizations, Projects, Database migrations.
- Phase 2: Document upload, Document storage, Text extraction, Document processing.
- Phase 3: AI requirement extraction, Structured output, Human review, Source traceability.
- Phase 4: Compliance register, Requirement assignments, Evidence management, Review workflow.
- Phase 5: Deadline monitoring, Dashboard, Reporting, Audit history.
- Phase 6: Security testing, Integration testing, Docker deployment, Documentation.

## 11. TESTING REQUIREMENTS
Unit and integration tests for: Authentication, Organization isolation, Project authorization, Document uploads, PDF extraction, OCR failures, AI JSON validation, Requirement source references, Requirement approval, Evidence submission, Evidence rejection, Deadline calculation, Compliance calculation, Report generation, plus malicious/misleading instructions inside uploaded documents. Never claim a feature is working unless implemented and tested.

## 12. IMPORTANT PRODUCT CONSTRAINTS
Compliance management assistant, not legal authority or certified engineering inspection service. English first, i18n-ready for Nepali localization. Nepal-focused terminology without hardcoding one department's rules.

## 13. EXPECTED DELIVERABLES
Architecture, risks/assumptions, DB schema, implementation plan, working frontend, working backend, DB migrations, document-processing service, AI integration, Docker Compose, `.env.example`, seed data, automated tests, README, API docs, deployment instructions. End-to-end workflow from project creation through compliance report generation.
