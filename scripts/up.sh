#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"
readonly ENV_FILE="$ROOT_DIR/.env"
readonly FIRECRAWL_DIR="$ROOT_DIR/.vendor/firecrawl"
readonly FIRECRAWL_COMPOSE="$FIRECRAWL_DIR/docker-compose.yaml"
readonly FIRECRAWL_OVERRIDE="$ROOT_DIR/infra/firecrawl.override.yml"
readonly APP_COMPOSE="$ROOT_DIR/infra/docker-compose.app.yml"
readonly ENV_VALIDATOR="$SCRIPT_DIR/validate-env.sh"

fail() {
  printf 'Error: %s\n' "$*" >&2
  exit 1
}

require_command() {
  local command_name="$1"
  local install_hint="$2"

  command -v "$command_name" >/dev/null 2>&1 ||
    fail "Required command '$command_name' was not found. $install_hint"
}

read_env_value() {
  local key="$1"
  awk -v key="$key" '
    index($0, key "=") == 1 { value = substr($0, length(key) + 2) }
    END { print value }
  ' "$ENV_FILE"
}

validate_ipv4() {
  local label="$1"
  local value="$2"
  local first second third fourth octet
  if [[ ! "$value" =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]]; then
    fail "$label must be an IPv4 address; received '$value'."
  fi
  IFS=. read -r first second third fourth <<<"$value"
  for octet in "$first" "$second" "$third" "$fourth"; do
    (( 10#$octet <= 255 )) ||
      fail "$label contains an invalid IPv4 octet; received '$value'."
  done
}

validate_doh_network() {
  local subnet="$1"
  local proxy_ip="$2"
  local subnet_ip

  [[ "$subnet" =~ ^([0-9]{1,3}\.){3}0/24$ ]] ||
    fail "FIRECRAWL_DOH_SUBNET must be an IPv4 /24 ending in .0/24; received '$subnet'."
  subnet_ip="${subnet%/24}"
  validate_ipv4 FIRECRAWL_DOH_SUBNET "$subnet_ip"
  validate_ipv4 FIRECRAWL_DOH_PROXY_IP "$proxy_ip"
  [[ "${subnet_ip%.*}" == "${proxy_ip%.*}" && "${proxy_ip##*.}" != "0" && "${proxy_ip##*.}" != "255" ]] ||
    fail "FIRECRAWL_DOH_PROXY_IP must be a usable address inside FIRECRAWL_DOH_SUBNET."
}

validate_https_url() {
  local label="$1"
  local value="$2"
  [[ "$value" =~ ^https://[^[:space:]]+$ ]] ||
    fail "$label must be a non-empty https:// URL."
}

firecrawl_compose() {
  PORT="$firecrawl_host_binding" \
  FIRECRAWL_HOST_PORT="$firecrawl_host_binding" \
  FIRECRAWL_GIT_SHA="$firecrawl_git_sha" \
  INTERNAL_PORT=3002 \
  FIRECRAWL_DOH_SUBNET="$configured_firecrawl_doh_subnet" \
  FIRECRAWL_DOH_PROXY_IP="$configured_firecrawl_doh_proxy_ip" \
  FIRECRAWL_DOH_UPSTREAM="$configured_firecrawl_doh_upstream" \
  FIRECRAWL_DOH_BOOTSTRAP="$configured_firecrawl_doh_bootstrap" \
  docker compose \
    --project-directory "$FIRECRAWL_DIR" \
    --env-file "$ENV_FILE" \
    -f "$FIRECRAWL_COMPOSE" \
    -f "$FIRECRAWL_OVERRIDE" \
    "$@"
}

wait_for_foundationdb_init() {
  local container_id
  local container_ids
  local container_exit_code
  local container_number
  local container_oneoff
  local container_project
  local container_service
  local container_state
  local expected_project
  local wait_result

  printf 'Waiting for FoundationDB initialization to finish ...\n'
  # Compose v5 `wait SERVICE` reports "no containers" when this one-shot has
  # already exited. Resolve the exact service container through the same
  # Compose project instead, then Docker-wait that immutable container ID.
  container_ids="$(firecrawl_compose ps --all --quiet foundationdb-init)" ||
    fail "FoundationDB initialization container could not be resolved from the Firecrawl Compose project."
  [[ -n "$container_ids" ]] ||
    fail "FoundationDB initialization container was not created. Run ./scripts/logs.sh firecrawl for diagnostics."
  if [[ "$container_ids" == *$'\n'* ]]; then
    firecrawl_compose ps --all foundationdb-init >&2 || true
    fail "FoundationDB initialization resolved to multiple containers; refusing to choose one."
  fi
  container_id="$container_ids"

  expected_project="$(firecrawl_compose config --format json | awk '
    match($0, /"name"[[:space:]]*:[[:space:]]*"[^"]+"/) {
      value = substr($0, RSTART, RLENGTH)
      split(value, fields, "\"")
      print fields[4]
      exit
    }
  ')"
  [[ -n "$expected_project" ]] ||
    fail "Firecrawl Compose project name could not be resolved."
  container_project="$(docker inspect --format '{{index .Config.Labels "com.docker.compose.project"}}' "$container_id")"
  container_service="$(docker inspect --format '{{index .Config.Labels "com.docker.compose.service"}}' "$container_id")"
  container_number="$(docker inspect --format '{{index .Config.Labels "com.docker.compose.container-number"}}' "$container_id")"
  container_oneoff="$(docker inspect --format '{{index .Config.Labels "com.docker.compose.oneoff"}}' "$container_id")"
  if [[ "$container_project" != "$expected_project" ||
        "$container_service" != "foundationdb-init" ||
        "$container_number" != "1" ||
        "$container_oneoff" != "False" ]]; then
    fail "FoundationDB initialization container labels do not match the expected Firecrawl service; refusing to inspect an ambiguous target."
  fi

  wait_result="$(docker wait "$container_id")" || {
    firecrawl_compose ps --all foundationdb-init >&2 || true
    fail "Docker could not wait for the FoundationDB initialization container. Run ./scripts/logs.sh firecrawl for diagnostics."
  }
  [[ "$wait_result" =~ ^[0-9]+$ ]] ||
    fail "Docker returned an invalid FoundationDB initialization exit code."
  container_state="$(docker inspect --format '{{.State.Status}}' "$container_id")"
  container_exit_code="$(docker inspect --format '{{.State.ExitCode}}' "$container_id")"
  if [[ "$container_state" != "exited" ||
        "$container_exit_code" != "$wait_result" ||
        "$container_exit_code" != "0" ]]; then
    firecrawl_compose ps --all foundationdb-init >&2 || true
    firecrawl_compose logs --tail 100 foundationdb-init >&2 || true
    fail "FoundationDB initialization must finish as Exited (0); inspect the diagnostics above."
  fi
  printf 'FoundationDB initialization completed with exit code 0.\n'
}

validate_firecrawl_provenance() {
  local api_container_id
  local build_sha
  local current_commit
  local image_id
  local runtime_sha

  current_commit="$(git -C "$FIRECRAWL_DIR" rev-parse HEAD)" ||
    fail "Firecrawl checkout commit could not be read after the build."
  [[ "$current_commit" == "$firecrawl_git_sha" ]] ||
    fail "Firecrawl checkout changed during the build; refusing to continue."
  [[ -z "$(git -C "$FIRECRAWL_DIR" status --porcelain)" ]] ||
    fail "Firecrawl checkout became dirty during the build; upstream source must remain unmodified."

  api_container_id="$(firecrawl_compose ps --quiet api)"
  [[ -n "$api_container_id" ]] ||
    fail "Firecrawl API container is not running, so build provenance cannot be verified."
  build_sha="$(docker exec "$api_container_id" cat /app/BUILD_SHA)" ||
    fail "Firecrawl /app/BUILD_SHA could not be read."
  runtime_sha="$(docker exec "$api_container_id" printenv FIRECRAWL_BUILD_SHA)" ||
    fail "Firecrawl FIRECRAWL_BUILD_SHA could not be read."
  [[ "$build_sha" == "$firecrawl_git_sha" ]] ||
    fail "Firecrawl /app/BUILD_SHA does not match the verified checkout commit. Rebuild with ./scripts/up.sh."
  [[ "$runtime_sha" == "$firecrawl_git_sha" ]] ||
    fail "Firecrawl FIRECRAWL_BUILD_SHA does not match the verified checkout commit. Rebuild with ./scripts/up.sh."

  image_id="$(docker inspect --format '{{.Image}}' "$api_container_id")" ||
    fail "Firecrawl image ID could not be inspected."
  printf 'Firecrawl build provenance verified: commit %s, image %s.\n' "$firecrawl_git_sha" "$image_id"
}

validate_firecrawl_dns() {
  local container_id
  local dns_json
  local service

  for service in api playwright-service; do
    container_id="$(firecrawl_compose ps --quiet "$service")"
    [[ -n "$container_id" ]] || fail "Firecrawl $service container is not running."
    dns_json="$(docker inspect --format '{{json .HostConfig.Dns}}' "$container_id")"
    [[ "$dns_json" == "[\"$configured_firecrawl_doh_proxy_ip\"]" ]] ||
      fail "Firecrawl $service is not using only the configured DoH bridge."
    docker exec "$container_id" node -e \
      'require("node:dns").resolve4("example.com", (error, addresses) => process.exit(error || addresses.length === 0 ? 1 : 0))' ||
      fail "Firecrawl $service could not resolve a public hostname through the DoH bridge."
  done
  printf 'Firecrawl DNS-over-HTTPS bridge verified for api and playwright-service.\n'
}

app_compose() {
  APP_PORT="$app_port" \
  FIRECRAWL_BASE_URL="$configured_firecrawl_base_url" \
  FIRECRAWL_REQUEST_TIMEOUT_SECONDS="$configured_firecrawl_timeout" \
  DNS_OVER_HTTPS_BASE_URL="$configured_dns_over_https_base_url" \
  FIRECRAWL_VERSION="$configured_firecrawl_version" \
  ALLOW_PRIVATE_NETWORK="$configured_allow_private_network" \
  MAX_CRAWL_PAGES="$configured_max_crawl_pages" \
  MAX_CRAWL_DEPTH="$configured_max_crawl_depth" \
  MAX_CRAWL_CONCURRENCY="$configured_max_crawl_concurrency" \
  docker compose \
    --project-directory "$ROOT_DIR" \
    --env-file "$ENV_FILE" \
    -f "$APP_COMPOSE" \
    "$@"
}

wait_for_url() {
  local label="$1"
  local url="$2"
  local timeout_seconds="$3"
  local compose_scope="$4"
  local deadline=$((SECONDS + timeout_seconds))
  local curl_args=(--fail --silent --show-error --max-time 5)

  if [[ "$compose_scope" == "firecrawl" ]]; then
    curl_args+=(--header 'X-Crawler-Console-Debug: 1')
  fi

  printf 'Waiting up to %s seconds for %s ...\n' "$timeout_seconds" "$label"
  until curl "${curl_args[@]}" "$url" >/dev/null 2>&1; do
    if (( SECONDS >= deadline )); then
      printf 'Timed out waiting for %s at %s.\n' "$label" "$url" >&2
      if [[ "$compose_scope" == "firecrawl" ]]; then
        firecrawl_compose ps >&2 || true
        firecrawl_compose logs --tail 100 api firecrawl-debug-proxy >&2 || true
        printf 'Run ./scripts/logs.sh firecrawl for full diagnostics.\n' >&2
      else
        app_compose ps >&2 || true
        app_compose logs --tail 100 backend frontend >&2 || true
        printf 'Run ./scripts/logs.sh app for full diagnostics.\n' >&2
      fi
      return 1
    fi
    sleep 2
  done
  printf '%s is ready.\n' "$label"
}

# Keep the validation helpers sourceable for isolated regression tests without
# running a build or changing the shared Docker stack.
if [[ "${BASH_SOURCE[0]}" != "$0" ]]; then
  return 0
fi

require_command docker "Install Docker Desktop or Docker Engine with Compose v2."
require_command curl "Install curl with your operating system package manager."
require_command awk "Install awk with your operating system base utilities."
docker compose version >/dev/null 2>&1 ||
  fail "Docker Compose v2 is required. Install the Docker Compose plugin and retry."
compose_version="$(docker compose version --short | sed 's/^v//; s/-.*$//')"
IFS=. read -r compose_major compose_minor compose_patch <<<"$compose_version"
if [[ ! "$compose_major" =~ ^[0-9]+$ || ! "$compose_minor" =~ ^[0-9]+$ || ! "${compose_patch:-0}" =~ ^[0-9]+$ ]] ||
   (( compose_major < 2 )) ||
   (( compose_major == 2 && compose_minor < 24 )) ||
   (( compose_major == 2 && compose_minor == 24 && ${compose_patch:-0} < 4 )); then
  fail "Docker Compose 2.24.4 or newer is required for the secure Firecrawl port override; found '$compose_version'."
fi
docker info >/dev/null 2>&1 ||
  fail "The Docker daemon is not available. Start Docker and retry."

if [[ ! -f "$ENV_FILE" ]]; then
  [[ -f "$ROOT_DIR/.env.example" ]] || fail "$ROOT_DIR/.env.example is missing."
  umask 077
  cp -- "$ROOT_DIR/.env.example" "$ENV_FILE"
  chmod 600 "$ENV_FILE"
  fail "created $ENV_FILE from .env.example with 0600 permissions. Replace POSTGRES_PASSWORD with at least 24 random characters, then run this command again."
fi

[[ -x "$ENV_VALIDATOR" ]] || fail "$ENV_VALIDATOR is missing or not executable."
"$ENV_VALIDATOR" --fix-permissions "$ENV_FILE"

configured_firecrawl_version="$(read_env_value FIRECRAWL_VERSION)"
if [[ "$configured_firecrawl_version" != "v2.11.162" ]]; then
  fail "FIRECRAWL_VERSION must be v2.11.162; received '$configured_firecrawl_version'."
fi

configured_firecrawl_base_url="$(read_env_value FIRECRAWL_BASE_URL)"
[[ -n "$configured_firecrawl_base_url" ]] || configured_firecrawl_base_url="http://firecrawl-api:3002"
configured_firecrawl_timeout="$(read_env_value FIRECRAWL_REQUEST_TIMEOUT_SECONDS)"
[[ -n "$configured_firecrawl_timeout" ]] || configured_firecrawl_timeout="75"
configured_dns_over_https_base_url="$(read_env_value DNS_OVER_HTTPS_BASE_URL)"
[[ -n "$configured_dns_over_https_base_url" ]] || configured_dns_over_https_base_url="https://dns.google/"
configured_allow_private_network="$(read_env_value ALLOW_PRIVATE_NETWORK)"
[[ -n "$configured_allow_private_network" ]] || configured_allow_private_network="false"
if [[ "$configured_allow_private_network" != "false" ]]; then
  fail "ALLOW_PRIVATE_NETWORK must remain false; private target crawling is outside this MVP."
fi
configured_allow_local_webhooks="$(read_env_value ALLOW_LOCAL_WEBHOOKS)"
[[ -n "$configured_allow_local_webhooks" ]] || configured_allow_local_webhooks="false"
if [[ "$configured_allow_local_webhooks" != "false" ]]; then
  fail "ALLOW_LOCAL_WEBHOOKS must remain false; Firecrawl private target access is not supported."
fi
configured_max_crawl_pages="$(read_env_value MAX_CRAWL_PAGES)"
[[ -n "$configured_max_crawl_pages" ]] || configured_max_crawl_pages="500"
configured_max_crawl_depth="$(read_env_value MAX_CRAWL_DEPTH)"
[[ -n "$configured_max_crawl_depth" ]] || configured_max_crawl_depth="5"
configured_max_crawl_concurrency="$(read_env_value MAX_CRAWL_CONCURRENCY)"
[[ -n "$configured_max_crawl_concurrency" ]] || configured_max_crawl_concurrency="5"

firecrawl_host_binding="$(read_env_value FIRECRAWL_HOST_PORT)"
[[ -n "$firecrawl_host_binding" ]] || firecrawl_host_binding="$(read_env_value PORT)"
[[ -n "$firecrawl_host_binding" ]] || firecrawl_host_binding="127.0.0.1:3002"
if [[ ! "$firecrawl_host_binding" =~ ^127\.0\.0\.1:[0-9]{1,5}$ ]]; then
  fail "FIRECRAWL_HOST_PORT must bind to 127.0.0.1 (for example 127.0.0.1:3002); received '$firecrawl_host_binding'."
fi
firecrawl_host_port_number="${firecrawl_host_binding##*:}"
if (( firecrawl_host_port_number < 1 || firecrawl_host_port_number > 65535 )); then
  fail "FIRECRAWL_HOST_PORT must use a port from 1 to 65535; received '$firecrawl_host_binding'."
fi
upstream_port_setting="$(read_env_value PORT)"
if [[ "$upstream_port_setting" != '${FIRECRAWL_HOST_PORT}' && "$upstream_port_setting" != "$firecrawl_host_binding" ]]; then
  fail "PORT must equal FIRECRAWL_HOST_PORT (or the literal \${FIRECRAWL_HOST_PORT}) so Firecrawl remains loopback-only."
fi

configured_firecrawl_doh_subnet="$(read_env_value FIRECRAWL_DOH_SUBNET)"
[[ -n "$configured_firecrawl_doh_subnet" ]] || configured_firecrawl_doh_subnet="172.30.53.0/24"
configured_firecrawl_doh_proxy_ip="$(read_env_value FIRECRAWL_DOH_PROXY_IP)"
[[ -n "$configured_firecrawl_doh_proxy_ip" ]] || configured_firecrawl_doh_proxy_ip="172.30.53.53"
configured_firecrawl_doh_upstream="$(read_env_value FIRECRAWL_DOH_UPSTREAM)"
[[ -n "$configured_firecrawl_doh_upstream" ]] || configured_firecrawl_doh_upstream="https://dns.google/dns-query"
configured_firecrawl_doh_bootstrap="$(read_env_value FIRECRAWL_DOH_BOOTSTRAP)"
[[ -n "$configured_firecrawl_doh_bootstrap" ]] || configured_firecrawl_doh_bootstrap="https://8.8.8.8/dns-query"
validate_doh_network "$configured_firecrawl_doh_subnet" "$configured_firecrawl_doh_proxy_ip"
validate_https_url FIRECRAWL_DOH_UPSTREAM "$configured_firecrawl_doh_upstream"
validate_https_url FIRECRAWL_DOH_BOOTSTRAP "$configured_firecrawl_doh_bootstrap"

app_port="$(read_env_value APP_PORT)"
[[ -n "$app_port" ]] || app_port="8088"
if [[ ! "$app_port" =~ ^[0-9]{1,5}$ ]] || (( app_port < 1 || app_port > 65535 )); then
  fail "APP_PORT must be an integer from 1 to 65535; received '$app_port'."
fi

firecrawl_ready_timeout="$(read_env_value FIRECRAWL_READY_TIMEOUT_SECONDS)"
[[ "$firecrawl_ready_timeout" =~ ^[0-9]+$ ]] || firecrawl_ready_timeout="240"
app_ready_timeout="$(read_env_value APP_READY_TIMEOUT_SECONDS)"
[[ "$app_ready_timeout" =~ ^[0-9]+$ ]] || app_ready_timeout="120"

FIRECRAWL_VERSION="$configured_firecrawl_version" "$SCRIPT_DIR/bootstrap-firecrawl.sh"
[[ -f "$FIRECRAWL_COMPOSE" ]] || fail "Firecrawl bootstrap did not create $FIRECRAWL_COMPOSE."
firecrawl_git_sha="$(git -C "$FIRECRAWL_DIR" rev-parse HEAD)" ||
  fail "Firecrawl checkout commit could not be read after bootstrap."
[[ "$firecrawl_git_sha" =~ ^[0-9a-f]{40}$ ]] ||
  fail "Firecrawl checkout did not resolve to a full Git commit."
[[ -z "$(git -C "$FIRECRAWL_DIR" status --porcelain)" ]] ||
  fail "Firecrawl checkout contains local changes after bootstrap."

printf 'Building and starting Firecrawl %s ...\n' "$(read_env_value FIRECRAWL_VERSION)"
firecrawl_compose up --build --detach
wait_for_foundationdb_init
wait_for_url \
  "Firecrawl readiness" \
  "http://$firecrawl_host_binding/v0/health/readiness" \
  "$firecrawl_ready_timeout" \
  firecrawl
validate_firecrawl_provenance
validate_firecrawl_dns

printf 'Building and starting the crawler console ...\n'
app_compose up --build --detach
wait_for_url \
  "crawler console" \
  "http://127.0.0.1:$app_port/api/health/live" \
  "$app_ready_timeout" \
  app

printf '\nCrawler console: http://localhost:%s\n' "$app_port"
printf 'Firecrawl debug endpoint: http://%s (loopback CLI only; send X-Crawler-Console-Debug: 1)\n' "$firecrawl_host_binding"
printf 'Logs: ./scripts/logs.sh\n'
printf 'Smoke test: ./scripts/smoke-test.sh\n'
