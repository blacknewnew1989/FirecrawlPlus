#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"
readonly FIRECRAWL_DIR="$ROOT_DIR/.vendor/firecrawl"
readonly FIRECRAWL_COMPOSE="$FIRECRAWL_DIR/docker-compose.yaml"
readonly FIRECRAWL_OVERRIDE="$ROOT_DIR/infra/firecrawl.override.yml"
readonly APP_COMPOSE="$ROOT_DIR/infra/docker-compose.app.yml"

fail() {
  printf 'Error: %s\n' "$*" >&2
  exit 1
}

command -v docker >/dev/null 2>&1 ||
  fail "Required command 'docker' was not found. Install Docker Desktop or Docker Engine."
docker compose version >/dev/null 2>&1 ||
  fail "Docker Compose v2 is required. Install the Docker Compose plugin and retry."
docker info >/dev/null 2>&1 ||
  fail "The Docker daemon is not available. Start Docker and retry."

env_file="$ROOT_DIR/.env"
[[ -f "$env_file" ]] || env_file="$ROOT_DIR/.env.example"
[[ -f "$env_file" ]] || fail "Neither .env nor .env.example exists at the repository root."

printf 'Stopping crawler console containers (volumes are retained) ...\n'
docker compose \
  --project-directory "$ROOT_DIR" \
  --env-file "$env_file" \
  -f "$APP_COMPOSE" \
  down --remove-orphans

if [[ -f "$FIRECRAWL_COMPOSE" ]]; then
  printf 'Stopping Firecrawl containers (volumes and .vendor are retained) ...\n'
  docker compose \
    --project-directory "$FIRECRAWL_DIR" \
    --env-file "$env_file" \
    -f "$FIRECRAWL_COMPOSE" \
    -f "$FIRECRAWL_OVERRIDE" \
    down --remove-orphans
else
  printf 'Firecrawl checkout is absent; nothing to stop for Firecrawl.\n'
fi

printf 'All available services are stopped. Docker volumes and %s were preserved.\n' "$FIRECRAWL_DIR"
