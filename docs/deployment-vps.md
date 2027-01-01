# VPS Deployment & GitHub Actions CI/CD Guide

This guide explains how to deploy **Project Compliance Intelligence (PCI)** to a Linux VPS using GitHub Actions (`.github/workflows/deploy-vps.yml`), GitHub Container Registry (`ghcr.io`), and `docker-compose.prod.yml`.

---

## 1. Architecture on the VPS

- `postgres` (PostgreSQL 16) — **internal Docker network only** (not exposed publicly)
- `document-intelligence` (FastAPI + PyMuPDF + Tesseract) — **internal Docker network only**
- `api` (ASP.NET Core 8) — bound to `127.0.0.1:5050`
- `web` (Next.js standalone) — bound to `127.0.0.1:3000`
- Reverse proxy (Caddy or Nginx) — terminates HTTPS on ports `80`/`443` and proxies to `127.0.0.1:3000` and `127.0.0.1:5050`.

Pre-built images are compiled in GitHub Actions and pushed to `ghcr.io/<owner>/pci-*`, so your VPS does not need heavy CPU/RAM for builds.

---

## 2. One-Time VPS Preparation (Ubuntu 22.04 / 24.04)

### 2.1 Install Docker & Docker Compose Plugin
```bash
curl -fsSL https://get.docker.com | sh
sudo usermod -aG docker $USER
newgrp docker
docker --version
docker compose version
```

### 2.2 Create Application Directory & `.env`
```bash
sudo mkdir -p /opt/pci/infra/postgres/init
sudo chown -R $USER:$USER /opt/pci
```
Copy `.env.production.example` to `/opt/pci/.env` and replace all placeholder secrets:
```bash
nano /opt/pci/.env
chmod 600 /opt/pci/.env
```
> **Important:**
> - `InternalAuth__SharedSecret` and `INTERNAL_HMAC_SECRET` **must match**.
> - `Jwt__SecretKey` must be at least 32 random characters (`openssl rand -base64 48`).
> - `Cors__AllowedOrigins__0` must match your frontend URL (e.g. `https://app.example.com`).
> - `NEXT_PUBLIC_API_BASE_URL` must match your public API URL (e.g. `https://api.example.com`).

### 2.3 Generate an SSH Key for GitHub Actions
On your local machine (or VPS):
```bash
ssh-keygen -t ed25519 -C "github-actions-pci" -f pci_deploy_key -N ""
```
Add the **public key** (`pci_deploy_key.pub`) to the VPS deploy user's `~/.ssh/authorized_keys`:
```bash
mkdir -p ~/.ssh && chmod 700 ~/.ssh
cat pci_deploy_key.pub >> ~/.ssh/authorized_keys
chmod 600 ~/.ssh/authorized_keys
```
Copy the **private key** (`pci_deploy_key`) into the `VPS_SSH_KEY` GitHub secret.

### 2.4 Firewall (UFW)
```bash
sudo ufw allow OpenSSH
sudo ufw allow 80/tcp
sudo ufw allow 443/tcp
sudo ufw enable
```

---

## 3. Configure GitHub Repository Secrets & Variables

Go to **GitHub Repository → Settings → Secrets and variables → Actions**.

### Required Secrets
| Secret Name | Example / Description |
| --- | --- |
| `VPS_HOST` | `203.0.113.10` or `server.example.com` |
| `VPS_USER` | `ubuntu` or `deploy` (must be in the `docker` group) |
| `VPS_SSH_KEY` | Full contents of private SSH key (`pci_deploy_key`) |
| `VPS_PORT` | Optional — defaults to `22` |
| `VPS_APP_DIR` | Optional — defaults to `/opt/pci` |

### Required Variables (or set defaults in workflow)
| Variable Name | Example / Description |
| --- | --- |
| `NEXT_PUBLIC_API_BASE_URL` | `https://api.example.com` (baked into the Next.js image at build time) |

---

## 4. Reverse Proxy with Automatic HTTPS (Caddy Example)

Install Caddy and configure `/etc/caddy/Caddyfile`:
```caddyfile
app.example.com {
    reverse_proxy 127.0.0.1:3000
}

api.example.com {
    reverse_proxy 127.0.0.1:5050
}
```
Reload Caddy:
```bash
sudo systemctl reload caddy
```

---

## 5. Triggering a Deployment

1. Push your code to the `main` branch on GitHub.
2. `.github/workflows/ci.yml` runs all tests and builds.
3. `.github/workflows/deploy-vps.yml` builds and pushes Docker images to GHCR, uploads `docker-compose.prod.yml` and `infra/vps/deploy.sh` to the VPS, pulls the new images, restarts containers, and verifies health checks.
4. You can also trigger a deployment manually from **Actions → Deploy to VPS → Run workflow**.

---

## 6. Database Migrations

Database migrations run **automatically on every deployment**:
1. `.github/workflows/deploy-vps.yml` generates an idempotent SQL script (`migrations.sql`) using `dotnet ef migrations script --idempotent`.
2. It uploads `migrations.sql` to the VPS via SCP.
3. `deploy.sh` starts `postgres`, waits until `pg_isready` succeeds, and applies `migrations.sql` inside the container with `psql -v ON_ERROR_STOP=1` **before** restarting `api`.

You do not need to expose PostgreSQL port `5432` publicly.

If you ever need to apply migrations manually from your local machine:
```bash
cd services/api
dotnet tool run dotnet-ef database update \
  --project src/PCI.Infrastructure \
  --startup-project src/PCI.Api \
  --connection "Host=127.0.0.1;Port=5432;Database=pci_db;Username=pci_user;Password=<PASSWORD>"
```

---

## 7. Verification & Rollback

### Check status & logs on VPS
```bash
cd /opt/pci
docker compose -f docker-compose.prod.yml ps
docker compose -f docker-compose.prod.yml logs -f api web document-intelligence
curl -sf http://127.0.0.1:5050/api/v1/health
```

### Roll back to a previous commit SHA
```bash
cd /opt/pci
IMAGE_TAG=<previous-commit-sha> bash deploy.sh
```
