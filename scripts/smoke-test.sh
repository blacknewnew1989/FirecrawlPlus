#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"

fail() {
  printf 'Smoke test failed: %s\n' "$*" >&2
  exit 1
}

require_command() {
  local command_name="$1"
  local install_hint="$2"

  command -v "$command_name" >/dev/null 2>&1 ||
    fail "Required command '$command_name' was not found. $install_hint"
}

require_command curl "Install curl with your operating system package manager."
require_command jq "Install jq from https://jqlang.github.io/jq/download/."
require_command mktemp "Install standard operating system utilities."

env_file="$ROOT_DIR/.env"
[[ -f "$env_file" ]] || env_file="$ROOT_DIR/.env.example"
[[ -f "$env_file" ]] || fail "Neither .env nor .env.example exists at the repository root."

read_env_value() {
  local key="$1"
  awk -v key="$key" '
    index($0, key "=") == 1 { value = substr($0, length(key) + 2) }
    END { print value }
  ' "$env_file"
}

app_port="$(read_env_value APP_PORT)"
[[ -n "$app_port" ]] || app_port="8088"
base_url="${SMOKE_BASE_URL:-http://127.0.0.1:$app_port}"
scrape_target="${SMOKE_SCRAPE_URL:-https://example.com}"
map_target="${SMOKE_MAP_URL:-https://docs.firecrawl.dev}"
crawl_target="${SMOKE_CRAWL_URL:-https://docs.firecrawl.dev}"

firecrawl_host_binding="$(read_env_value FIRECRAWL_HOST_PORT)"
[[ -n "$firecrawl_host_binding" ]] || firecrawl_host_binding="$(read_env_value PORT)"
[[ -n "$firecrawl_host_binding" ]] || firecrawl_host_binding="127.0.0.1:3002"
firecrawl_ready_url="${FIRECRAWL_READY_URL:-http://$firecrawl_host_binding/v0/health/readiness}"

crawl_timeout_seconds="${SMOKE_CRAWL_TIMEOUT_SECONDS:-180}"
[[ "$crawl_timeout_seconds" =~ ^[0-9]+$ ]] || fail "SMOKE_CRAWL_TIMEOUT_SECONDS must be a positive integer."
(( crawl_timeout_seconds > 0 )) || fail "SMOKE_CRAWL_TIMEOUT_SECONDS must be greater than zero."

backend_timeout_seconds="$(read_env_value FIRECRAWL_REQUEST_TIMEOUT_SECONDS)"
[[ -n "$backend_timeout_seconds" ]] || backend_timeout_seconds="75"
[[ "$backend_timeout_seconds" =~ ^[0-9]+$ ]] ||
  fail "FIRECRAWL_REQUEST_TIMEOUT_SECONDS must be a positive integer."
(( backend_timeout_seconds >= 1 && backend_timeout_seconds <= 300 )) ||
  fail "FIRECRAWL_REQUEST_TIMEOUT_SECONDS must be from 1 to 300."
request_timeout_seconds="${SMOKE_REQUEST_TIMEOUT_SECONDS:-$((backend_timeout_seconds + 10))}"
[[ "$request_timeout_seconds" =~ ^[0-9]+$ ]] ||
  fail "SMOKE_REQUEST_TIMEOUT_SECONDS must be a positive integer."
(( request_timeout_seconds > backend_timeout_seconds )) ||
  fail "SMOKE_REQUEST_TIMEOUT_SECONDS must be greater than FIRECRAWL_REQUEST_TIMEOUT_SECONDS."

smoke_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/crawler-console-smoke.XXXXXX")"
cleanup() {
  [[ -n "${smoke_tmp_dir:-}" && -d "$smoke_tmp_dir" ]] && rm -rf -- "$smoke_tmp_dir"
}
trap cleanup EXIT

request_json() {
  local method="$1"
  local url="$2"
  local output_file="$3"
  local payload="${4:-}"
  local http_code

  if [[ -n "$payload" ]]; then
    http_code="$(curl \
      --silent \
      --show-error \
      --connect-timeout 10 \
      --max-time "$request_timeout_seconds" \
      --request "$method" \
      --header 'Accept: application/json' \
      --header 'Content-Type: application/json' \
      --data "$payload" \
      --output "$output_file" \
      --write-out '%{http_code}' \
      "$url")" || fail "Request to $url could not be completed."
  else
    http_code="$(curl \
      --silent \
      --show-error \
      --connect-timeout 10 \
      --max-time "$request_timeout_seconds" \
      --request "$method" \
      --header 'Accept: application/json' \
      --output "$output_file" \
      --write-out '%{http_code}' \
      "$url")" || fail "Request to $url could not be completed."
  fi

  if [[ ! "$http_code" =~ ^2[0-9][0-9]$ ]]; then
    printf 'HTTP %s from %s\n' "$http_code" "$url" >&2
    jq -c . "$output_file" >&2 2>/dev/null || sed -n '1,20p' "$output_file" >&2
    return 1
  fi
}

assert_debug_proxy_rejected() {
  local probe_name="$1"
  shift
  local headers_file="$smoke_tmp_dir/debug-$probe_name.headers"
  local http_code

  http_code="$(curl \
    --silent \
    --show-error \
    --connect-timeout 10 \
    --max-time 20 \
    --dump-header "$headers_file" \
    --output /dev/null \
    --write-out '%{http_code}' \
    "$@" \
    "$firecrawl_ready_url")" || fail "Debug proxy rejection probe '$probe_name' could not be completed."

  [[ "$http_code" == "403" ]] ||
    fail "Debug proxy probe '$probe_name' returned HTTP $http_code instead of 403."
  if grep -Eiq '^Access-Control-Allow-' "$headers_file"; then
    fail "Debug proxy probe '$probe_name' exposed an Access-Control-Allow-* header."
  fi
}

printf '1/5 Checking backend liveness through the UI endpoint ...\n'
live_response="$smoke_tmp_dir/live.json"
request_json GET "$base_url/api/health/live" "$live_response" || fail "Backend liveness check returned an error."
jq -e '.success == true and .data.status == "ok"' "$live_response" >/dev/null ||
  fail "Backend liveness response did not match the API contract."

printf '2/5 Checking Firecrawl readiness directly and through the backend ...\n'
assert_debug_proxy_rejected no-header
assert_debug_proxy_rejected preflight \
  --request OPTIONS \
  --header 'Origin: https://evil.example' \
  --header 'Access-Control-Request-Method: POST'
assert_debug_proxy_rejected browser-origin \
  --header 'Origin: https://evil.example' \
  --header 'X-Crawler-Console-Debug: 1'
assert_debug_proxy_rejected fetch-metadata \
  --header 'Sec-Fetch-Site: cross-site' \
  --header 'Sec-Fetch-Mode: no-cors' \
  --header 'X-Crawler-Console-Debug: 1'
assert_debug_proxy_rejected rebound-host \
  --header 'Host: evil.example' \
  --header 'X-Crawler-Console-Debug: 1'
curl --fail --silent --show-error --connect-timeout 10 --max-time 20 \
  --header 'X-Crawler-Console-Debug: 1' \
  "$firecrawl_ready_url" >/dev/null ||
  fail "Firecrawl readiness endpoint is unavailable at $firecrawl_ready_url."
health_response="$smoke_tmp_dir/health.json"
request_json GET "$base_url/api/health" "$health_response" || fail "Backend health check returned an error."
jq -e '.success == true and .data.api == "ok" and .data.firecrawl == "ok"' "$health_response" >/dev/null ||
  fail "Backend health response reports Firecrawl as unavailable."

printf '3/5 Scraping %s ...\n' "$scrape_target"
scrape_response="$smoke_tmp_dir/scrape.json"
scrape_payload="$(jq -cn --arg url "$scrape_target" '{
  url: $url,
  formats: ["markdown", "links"],
  onlyMainContent: true,
  timeoutMs: 60000,
  maxAgeMs: 0
}')"
request_json \
  POST \
  "$base_url/api/scrape" \
  "$scrape_response" \
  "$scrape_payload" ||
  fail "Scrape request failed."
jq -e '.success == true and (.data.markdown | type == "string" and length > 0)' "$scrape_response" >/dev/null ||
  fail "Scrape response did not contain non-empty Markdown."
scrape_status="$(jq -r '.data.metadata.statusCode // "not provided"' "$scrape_response")"
printf 'Scrape succeeded (target status: %s).\n' "$scrape_status"

printf '4/5 Mapping public documentation site %s ...\n' "$map_target"
map_response="$smoke_tmp_dir/map.json"
map_payload="$(jq -cn --arg url "$map_target" '{url: $url, search: null, limit: 20}')"
request_json \
  POST \
  "$base_url/api/map" \
  "$map_response" \
  "$map_payload" ||
  fail "Map request failed."
jq -e '.success == true
  and (.data.links | type == "array" and length > 0)
  and (.data.count | type == "number" and . > 0)
  and .data.count == (.data.links | length)' "$map_response" >/dev/null ||
  fail "Map response did not contain a non-empty normalized URL list."
printf 'Map succeeded with %s link(s).\n' "$(jq -r '.data.count' "$map_response")"

printf '5/5 Starting a bounded crawl of %s (maximum 10 pages) ...\n' "$crawl_target"
crawl_start_response="$smoke_tmp_dir/crawl-start.json"
crawl_payload="$(jq -cn --arg url "$crawl_target" '{
  url: $url,
  limit: 10,
  maxDiscoveryDepth: 1,
  maxConcurrency: 2,
  includePaths: [],
  excludePaths: [],
  onlyMainContent: true
}')"
request_json \
  POST \
  "$base_url/api/crawls" \
  "$crawl_start_response" \
  "$crawl_payload" ||
  fail "Crawl start request failed."
jq -e '.success == true and (.data.id | type == "string" and length > 0)' "$crawl_start_response" >/dev/null ||
  fail "Crawl start response did not contain a job ID."
crawl_id="$(jq -r '.data.id' "$crawl_start_response")"
[[ "$crawl_id" =~ ^[A-Za-z0-9_-]{1,128}$ ]] || fail "Crawl job ID has an unsafe or unexpected format."

crawl_status_response="$smoke_tmp_dir/crawl-status.json"
crawl_deadline=$((SECONDS + crawl_timeout_seconds))
last_status="queued"
while (( SECONDS < crawl_deadline )); do
  request_json GET "$base_url/api/crawls/$crawl_id" "$crawl_status_response" ||
    fail "Crawl status request failed for job $crawl_id."
  jq -e '.success == true and (.data.status | type == "string") and (.data.pages | type == "array")' "$crawl_status_response" >/dev/null ||
    fail "Crawl status response did not match the API contract."
  last_status="$(jq -r '.data.status' "$crawl_status_response")"
  case "$last_status" in
    completed)
      jq -e '.data.completed > 0
        and .data.completed <= 10
        and (.data.pages | type == "array" and length > 0)' \
        "$crawl_status_response" >/dev/null ||
        fail "Crawl completed without a non-empty result set or exceeded limit=10."
      printf 'Crawl completed: %s/%s page(s), %s result document(s).\n' \
        "$(jq -r '.data.completed' "$crawl_status_response")" \
        "$(jq -r '.data.total' "$crawl_status_response")" \
        "$(jq -r '.data.pages | length' "$crawl_status_response")"
      printf '\nAll smoke tests passed.\n'
      exit 0
      ;;
    failed|cancelled)
      crawl_error="$(jq -r '.data.error // "No upstream reason was provided"' "$crawl_status_response")"
      fail "Crawl job $crawl_id ended as '$last_status'. Target/upstream diagnostic: $crawl_error"
      ;;
    queued|scraping)
      printf 'Crawl %s: status=%s, completed=%s/%s\n' \
        "$crawl_id" \
        "$last_status" \
        "$(jq -r '.data.completed' "$crawl_status_response")" \
        "$(jq -r '.data.total' "$crawl_status_response")"
      ;;
    *)
      fail "Crawl job $crawl_id returned unknown status '$last_status'."
      ;;
  esac
  sleep 3
done

fail "Crawl job $crawl_id did not reach a terminal state within ${crawl_timeout_seconds}s (last status: $last_status)."
