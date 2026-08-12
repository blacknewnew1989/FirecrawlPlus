#!/usr/bin/env bash
set -Eeuo pipefail

readonly BASE_URL="${E2E_BASE_URL:-http://127.0.0.1:8088}"
readonly REQUEST_TIMEOUT_SECONDS="${E2E_REQUEST_TIMEOUT_SECONDS:-15}"

fail() {
  printf 'Gateway error E2E failed: %s\n' "$*" >&2
  exit 1
}

for command_name in curl jq mktemp; do
  command -v "$command_name" >/dev/null 2>&1 ||
    fail "Required command '$command_name' was not found."
done
[[ "$REQUEST_TIMEOUT_SECONDS" =~ ^[0-9]+$ ]] && (( REQUEST_TIMEOUT_SECONDS > 0 )) ||
  fail "E2E_REQUEST_TIMEOUT_SECONDS must be a positive integer."

tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/crawler-console-gateway-e2e.XXXXXX")"
cleanup() {
  [[ -n "${tmp_dir:-}" && -d "$tmp_dir" ]] && rm -rf -- "$tmp_dir"
}
trap cleanup EXIT

assert_backend_unavailable() {
  local method="$1"
  local path="$2"
  local payload="${3:-}"
  local response_name="${path//\//_}"
  response_name="${response_name//\?/_}"
  local response_file="$tmp_dir/$response_name.json"
  local headers_file="$response_file.headers"
  local status
  local url="${BASE_URL%/}${path}"

  if [[ -n "$payload" ]]; then
    status="$(curl \
      --silent \
      --show-error \
      --connect-timeout 5 \
      --max-time "$REQUEST_TIMEOUT_SECONDS" \
      --request "$method" \
      --header 'Accept: application/json' \
      --header 'Content-Type: application/json' \
      --data "$payload" \
      --dump-header "$headers_file" \
      --output "$response_file" \
      --write-out '%{http_code}' \
      "$url")" || fail "Request to $url could not be completed."
  else
    status="$(curl \
      --silent \
      --show-error \
      --connect-timeout 5 \
      --max-time "$REQUEST_TIMEOUT_SECONDS" \
      --request "$method" \
      --header 'Accept: application/json' \
      --dump-header "$headers_file" \
      --output "$response_file" \
      --write-out '%{http_code}' \
      "$url")" || fail "Request to $url could not be completed."
  fi

  [[ "$status" == "502" || "$status" == "503" || "$status" == "504" ]] || {
    sed -n '1,20p' "$response_file" >&2
    fail "$method $path returned HTTP $status instead of a gateway failure."
  }

  grep -Eiq '^Content-Type:[[:space:]]*application/json([;[:space:]]|$)' "$headers_file" ||
    fail "$method $path did not return application/json."

  jq -e '
    .success == false
    and .error.code == "BACKEND_UNAVAILABLE"
    and (.error.message | type == "string" and length > 0)
    and (.error.traceId | type == "string" and length > 0)
  ' "$response_file" >/dev/null || {
    sed -n '1,20p' "$response_file" >&2
    fail "$method $path did not match the BACKEND_UNAVAILABLE contract."
  }

  if grep -Eiq '<html|backend:8080|127\.0\.0\.1:8081|connect\(\) failed|stack trace' "$response_file"; then
    fail "$method $path leaked HTML or an internal diagnostic."
  fi

  printf '%s %s -> HTTP %s BACKEND_UNAVAILABLE\n' "$method" "$path" "$status"
}

printf 'Gateway error E2E target: %s (Backend must be stopped)\n' "$BASE_URL"
ui_response="$tmp_dir/ui.html"
ui_status="$(curl \
  --silent \
  --show-error \
  --connect-timeout 5 \
  --max-time "$REQUEST_TIMEOUT_SECONDS" \
  --output "$ui_response" \
  --write-out '%{http_code}' \
  "${BASE_URL%/}/")" || fail "The frontend could not be reached; keep it running while Backend is stopped."
[[ "$ui_status" =~ ^2[0-9][0-9]$ ]] ||
  fail "The frontend returned HTTP $ui_status; this test requires only Backend to be stopped."

assert_backend_unavailable GET /api/health
assert_backend_unavailable GET /api/not-found
assert_backend_unavailable \
  POST \
  /api/scrape \
  '{"url":"https://example.com","formats":["markdown"]}'

printf 'All gateway error E2E checks passed.\n'
