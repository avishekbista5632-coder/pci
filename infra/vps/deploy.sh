#!/usr/bin/env bash
set -euo pipefail

APP_DIR="${APP_DIR:-$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)}"
COMPOSE_FILE="${COMPOSE_FILE:-docker-compose.prod.yml}"

cd "$APP_DIR"

if [ ! -f .env ]; then
  echo "ERROR: $APP_DIR/.env is missing. Copy .env.production.example to .env and configure secrets."
  exit 1
fi

echo "==> Validating compose configuration..."
docker compose -f "$COMPOSE_FILE" config --quiet

echo "==> Pulling images (IMAGE_TAG=${IMAGE_TAG:-from .env})..."
docker compose -f "$COMPOSE_FILE" pull

echo "==> Starting PostgreSQL and waiting for readiness..."
docker compose -f "$COMPOSE_FILE" up -d postgres
PG_WAIT=60
PG_ELAPSED=0
until docker compose -f "$COMPOSE_FILE" exec -T postgres sh -c 'pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB"' >/dev/null 2>&1; do
  if [ "$PG_ELAPSED" -ge "$PG_WAIT" ]; then
    echo "ERROR: PostgreSQL did not become ready within ${PG_WAIT}s."
    docker compose -f "$COMPOSE_FILE" logs --tail=50 postgres
    exit 1
  fi
  sleep 2
  PG_ELAPSED=$((PG_ELAPSED + 2))
done

if [ -f "$APP_DIR/migrations.sql" ]; then
  echo "==> Applying idempotent EF Core database migrations..."
  docker compose -f "$COMPOSE_FILE" exec -T postgres \
    sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1' < "$APP_DIR/migrations.sql"
  echo "==> Database migrations applied."
fi

echo "==> Starting all services..."
docker compose -f "$COMPOSE_FILE" up -d --remove-orphans

echo "==> Waiting for health checks..."
MAX_WAIT=120
ELAPSED=0
API_PORT="$(grep -E '^API_PORT=' .env | cut -d= -f2 || true)"
WEB_PORT="$(grep -E '^WEB_PORT=' .env | cut -d= -f2 || true)"
API_PORT="${API_PORT:-5050}"
WEB_PORT="${WEB_PORT:-3000}"

until curl -fsS "http://127.0.0.1:${API_PORT}/api/v1/health" >/dev/null 2>&1 \
  && curl -fsS "http://127.0.0.1:${WEB_PORT}" >/dev/null 2>&1; do
  if [ "$ELAPSED" -ge "$MAX_WAIT" ]; then
    echo "ERROR: Services did not become healthy within ${MAX_WAIT}s."
    docker compose -f "$COMPOSE_FILE" ps
    docker compose -f "$COMPOSE_FILE" logs --tail=50 api web document-intelligence
    exit 1
  fi
  sleep 5
  ELAPSED=$((ELAPSED + 5))
done

echo "==> Health check passed!"
docker compose -f "$COMPOSE_FILE" ps

echo "==> Pruning dangling images..."
docker image prune -f >/dev/null 2>&1 || true

echo "==> Deployment complete."
