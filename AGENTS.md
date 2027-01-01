# Project Compliance Intelligence (PCI) — Repository Context

This file provides essential architectural, operational, and contribution context for developers and AI coding agents working in this repository.

## Product Overview & Integrity Rules
- **PCI** is a Nepal-focused infrastructure project compliance and documentation management platform.
- PCI is a compliance management assistant, **not** a legal authority or certified engineering inspection service.
- **Human-in-the-loop invariant:** AI-extracted requirements always remain in `Pending Human Review` until verified by an authorized human reviewer. Uploaded evidence never auto-approves compliance.
- **Multi-tenant isolation:** Enforce organization and project RBAC and EF Core tenant query filters on all data access.
- **Secrets:** Never commit `.env`, API keys, JWT signing keys, HMAC secrets, or SSH keys. Use `.env.example` / `.env.production.example` for templates.

## Architecture & Service Map

| Component | Path | Tech Stack | Default Port | Health Endpoint |
| --- | --- | --- | --- | --- |
| Web Frontend | `apps/web` | Next.js 15 (App Router, standalone), React 19, TypeScript, MUI 6, React Query, Zod | `3000` | `GET /` |
| Core API | `services/api` | ASP.NET Core 8 Web API (`PCI.Domain`, `PCI.Application`, `PCI.Infrastructure`, `PCI.Api`), EF Core, QuestPDF, ClosedXML | `5050` | `GET /api/v1/health` |
| Document Intelligence | `services/document-intelligence` | Python 3.12 FastAPI, PyMuPDF, Tesseract OCR, python-docx, openpyxl, OpenAI-compatible LLM | `8000` | `GET /health` |
| Database | `.local/pgsql` (local) / Docker | PostgreSQL 16 (`pci_db`, `pgcrypto`, `pg_trgm`) | `55432` (local) / `5432` (Docker) | `pg_isready` |

### Inter-Service Communication
- **Web → API:** Uses `NEXT_PUBLIC_API_BASE_URL` (baked into the Next.js bundle **at build time**). The API allows the frontend origin via `Cors:AllowedOrigins` (`Cors__AllowedOrigins__0`).
- **API → Document Intelligence:** Uses `DocumentIntelligence:BaseUrl` and shared HMAC auth (`InternalAuth__SharedSecret` in API must match `INTERNAL_HMAC_SECRET` in Document Intelligence).
- **API → PostgreSQL:** Uses `ConnectionStrings__DefaultConnection`.
- **Root `.env` loading:** `PCI.Api/Program.cs` automatically reads the repository root `.env` during local execution.

## Local Development (Windows)
Run everything from Command Prompt with the provided launcher:
```bat
start-all.bat
```
Or run services individually:
1. **PostgreSQL:** `.local\pgsql\bin\pg_ctl.exe -D .local\pgdata -l .local\pg.log start` (port `55432`)
2. **Document Intelligence:** `cd services\document-intelligence && .venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000`
3. **API:** `cd services\api && dotnet run --project src\PCI.Api --launch-profile http`
4. **Web:** `cd apps\web && npm run dev`

### Database Migrations
```bash
cd services/api
dotnet tool run dotnet-ef database update --project src/PCI.Infrastructure --startup-project src/PCI.Api
```

## Automated Testing
- **API Unit & Integration Tests:** `cd services/api && dotnet test`
- **Document Intelligence Tests:** `cd services/document-intelligence && .venv/Scripts/python.exe -m pytest -v`
- **Frontend Checks:** `cd apps/web && npm run typecheck && npm run test && npm run build`

## Docker & CI/CD
- **Local/Compose:** `docker-compose.yml` builds from `infra/docker/*.Dockerfile`.
- **Production/VPS:** `docker-compose.prod.yml` runs pre-built images from GitHub Container Registry (`ghcr.io`) with internal-only DB/Doc-Intel networking and `127.0.0.1`-bound API/Web ports for a reverse proxy (Nginx/Caddy).
- **GitHub Actions:**
  - `.github/workflows/ci.yml` — builds, typechecks, and tests all three services on PRs and pushes to `main`.
  - `.github/workflows/deploy-vps.yml` — builds & pushes images to GHCR and deploys to the configured VPS over SSH via `infra/vps/deploy.sh`.
- See [docs/deployment-vps.md](docs/deployment-vps.md) for complete VPS setup and secrets configuration.
