#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"
readonly FIRECRAWL_DIR="$ROOT_DIR/.vendor/firecrawl"
readonly FIRECRAWL_COMPOSE="$FIRECRAWL_DIR/docker-compose.yaml"
readonly FIRECRAWL_OVERRIDE="$ROOT_DIR/infra/firecrawl.override.yml"
readonly APP_COMPOSE="$ROOT_DIR/infra/docker-compose.app.yml"

usage() {
  printf 'Usage: %s [all|app|firecrawl] [--follow]\n' "$0"
  printf 'Shows the last %s lines per service by default. Set LOG_TAIL to change it.\n' "${LOG_TAIL:-200}"
}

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

scope="${1:-all}"
follow_arg="${2:-}"
if [[ "$scope" == "--follow" ]]; then
  follow_arg="$scope"
  scope="all"
fi
case "$scope" in
  all|app|firecrawl)
    ;;
  -h|--help)
    usage
    exit 0
    ;;
  *)
    usage >&2
    fail "Unknown log scope '$scope'."
    ;;
esac
if [[ -n "$follow_arg" && "$follow_arg" != "--follow" ]]; then
  usage >&2
  fail "Unknown option '$follow_arg'."
fi

tail_lines="${LOG_TAIL:-200}"
[[ "$tail_lines" =~ ^[0-9]+$ ]] || fail "LOG_TAIL must be a non-negative integer."
env_file="$ROOT_DIR/.env"
[[ -f "$env_file" ]] || env_file="$ROOT_DIR/.env.example"
[[ -f "$env_file" ]] || fail "Neither .env nor .env.example exists at the repository root."

log_args=(logs --tail "$tail_lines")
[[ "$follow_arg" == "--follow" ]] && log_args+=(--follow)

app_logs() {
  docker compose \
    --project-directory "$ROOT_DIR" \
    --env-file "$env_file" \
    -f "$APP_COMPOSE" \
    "${log_args[@]}"
}

firecrawl_logs() {
  [[ -f "$FIRECRAWL_COMPOSE" ]] || fail "Firecrawl is not bootstrapped. Run ./scripts/bootstrap-firecrawl.sh first."
  docker compose \
    --project-directory "$FIRECRAWL_DIR" \
    --env-file "$env_file" \
    -f "$FIRECRAWL_COMPOSE" \
    -f "$FIRECRAWL_OVERRIDE" \
    "${log_args[@]}"
}

case "$scope" in
  app)
    app_logs
    ;;
  firecrawl)
    firecrawl_logs
    ;;
  all)
    if [[ "$follow_arg" == "--follow" ]]; then
      child_pids=()
      app_logs &
      child_pids+=("$!")
      firecrawl_logs &
      child_pids+=("$!")
      trap 'kill "${child_pids[@]}" >/dev/null 2>&1 || true' EXIT INT TERM
      wait "${child_pids[@]}"
    else
      printf 'Application logs\n'
      app_logs
      printf '\nFirecrawl logs\n'
      firecrawl_logs
    fi
    ;;
esac
