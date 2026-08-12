#!/usr/bin/env bash
set -Eeuo pipefail

readonly BASE_URL="${E2E_BASE_URL:-http://127.0.0.1:8088}"
readonly SCRAPE_TARGET="${E2E_SCRAPE_URL:-https://example.com}"
readonly SCRAPE_TIMEOUT_SECONDS="${E2E_STABILITY_SCRAPE_TIMEOUT_SECONDS:-120}"
readonly LIVE_TIMEOUT_SECONDS="${E2E_STABILITY_LIVE_TIMEOUT_SECONDS:-15}"
readonly BLOCKED_TIMEOUT_SECONDS="${E2E_STABILITY_BLOCKED_TIMEOUT_SECONDS:-15}"
readonly SCRAPE_COUNT=10
readonly LIVE_COUNT=100
readonly BLOCKED_COUNT=50

fail() {
  printf 'Stability E2E failed: %s\n' "$*" >&2
  exit 1
}

for command_name in curl jq mktemp; do
  command -v "$command_name" >/dev/null 2>&1 ||
    fail "Required command '$command_name' was not found."
done

for timeout_spec in \
  "E2E_STABILITY_SCRAPE_TIMEOUT_SECONDS:$SCRAPE_TIMEOUT_SECONDS" \
  "E2E_STABILITY_LIVE_TIMEOUT_SECONDS:$LIVE_TIMEOUT_SECONDS" \
  "E2E_STABILITY_BLOCKED_TIMEOUT_SECONDS:$BLOCKED_TIMEOUT_SECONDS"; do
  timeout_name="${timeout_spec%%:*}"
  timeout_value="${timeout_spec#*:}"
  [[ "$timeout_value" =~ ^[0-9]+$ ]] && (( timeout_value > 0 )) ||
    fail "$timeout_name must be a positive integer."
done

tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/crawler-console-stability-e2e.XXXXXX")"
cleanup() {
  [[ -n "${tmp_dir:-}" && -d "$tmp_dir" ]] && rm -rf -- "$tmp_dir"
}
trap cleanup EXIT

show_failure() {
  local label="$1"
  local status="$2"
  local response_file="$3"
  printf '%s returned HTTP %s or an invalid response.\n' "$label" "${status:-transport-error}" >&2
  if [[ -f "$response_file" ]]; then
    jq -c '{success, data: (if .data then {status: .data.status, markdownLength: (.data.markdown | length?)} else null end), error}' \
      "$response_file" >&2 2>/dev/null || true
  fi
}

run_live_request() {
  local index="$1"
  local response_file="$tmp_dir/live-$index.json"
  local status

  if ! status="$(curl \
    --silent \
    --show-error \
    --connect-timeout 5 \
    --max-time "$LIVE_TIMEOUT_SECONDS" \
    --header 'Accept: application/json' \
    --output "$response_file" \
    --write-out '%{http_code}' \
    "${BASE_URL%/}/api/health/live")"; then
    show_failure "Liveness request $index" "" "$response_file"
    return 1
  fi

  if [[ ! "$status" =~ ^2[0-9][0-9]$ ]] ||
     ! jq -e '.success == true and .data.status == "ok"' "$response_file" >/dev/null; then
    show_failure "Liveness request $index" "$status" "$response_file"
    return 1
  fi
}

run_blocked_request() {
  local index="$1"
  local response_file="$tmp_dir/blocked-$index.json"
  local status
  local target
  local payload

  if (( index % 2 == 0 )); then
    target='http://127.0.0.1/'
  else
    target='http://169.254.169.254/latest/meta-data/'
  fi
  payload="{\"url\":\"$target\",\"formats\":[\"markdown\"],\"onlyMainContent\":true,\"timeoutMs\":5000,\"maxAgeMs\":0}"

  if ! status="$(curl \
    --silent \
    --show-error \
    --connect-timeout 5 \
    --max-time "$BLOCKED_TIMEOUT_SECONDS" \
    --request POST \
    --header 'Accept: application/json' \
    --header 'Content-Type: application/json' \
    --data "$payload" \
    --output "$response_file" \
    --write-out '%{http_code}' \
    "${BASE_URL%/}/api/scrape")"; then
    show_failure "Blocked URL request $index" "" "$response_file"
    return 1
  fi

  if [[ "$status" != "403" ]] ||
     ! jq -e '
       .success == false
       and .error.code == "URL_NOT_ALLOWED"
       and (.error.message | type == "string" and length > 0)
       and (.error.traceId | type == "string" and length > 0)
     ' "$response_file" >/dev/null; then
    show_failure "Blocked URL request $index" "$status" "$response_file"
    return 1
  fi
}

run_scrape_request() {
  local index="$1"
  local response_file="$tmp_dir/scrape-$index.json"
  local status
  local payload

  payload="$(jq -cn --arg url "$SCRAPE_TARGET" '{url: $url, formats: ["markdown"], onlyMainContent: true, timeoutMs: 60000, maxAgeMs: 0}')"

  if ! status="$(curl \
    --silent \
    --show-error \
    --connect-timeout 10 \
    --max-time "$SCRAPE_TIMEOUT_SECONDS" \
    --request POST \
    --header 'Accept: application/json' \
    --header 'Content-Type: application/json' \
    --data "$payload" \
    --output "$response_file" \
    --write-out '%{http_code}' \
    "${BASE_URL%/}/api/scrape")"; then
    show_failure "Scrape request $index" "" "$response_file"
    return 1
  fi

  if [[ ! "$status" =~ ^2[0-9][0-9]$ ]] ||
     ! jq -e '
       .success == true
       and (.data.markdown | type == "string" and length > 0)
     ' "$response_file" >/dev/null; then
    show_failure "Scrape request $index" "$status" "$response_file"
    return 1
  fi
}

run_concurrent_batch() {
  local label="$1"
  local request_count="$2"
  local worker="$3"
  local index
  local failure_count=0
  local -a pids=()

  for (( index = 1; index <= request_count; index += 1 )); do
    "$worker" "$index" &
    pids+=("$!")
  done

  for (( index = 0; index < request_count; index += 1 )); do
    if ! wait "${pids[$index]}"; then
      (( failure_count += 1 ))
    fi
  done

  (( failure_count == 0 )) ||
    fail "$label had $failure_count failed request(s) out of $request_count."
  printf '%s: %s/%s passed.\n' "$label" "$request_count" "$request_count"
}

printf 'Stability E2E target: %s\n' "$BASE_URL"

printf '1/3 Running 100 concurrent Backend liveness requests ...\n'
live_started_at=$SECONDS
run_concurrent_batch 'Concurrent liveness' "$LIVE_COUNT" run_live_request
live_elapsed=$((SECONDS - live_started_at))
(( live_elapsed <= LIVE_TIMEOUT_SECONDS + 10 )) ||
  fail "Concurrent liveness batch exceeded its bounded window (${live_elapsed}s)."

printf '2/3 Running 50 concurrent private/metadata rejection requests ...\n'
blocked_started_at=$SECONDS
run_concurrent_batch 'Concurrent private/metadata rejection' "$BLOCKED_COUNT" run_blocked_request
blocked_elapsed=$((SECONDS - blocked_started_at))
(( blocked_elapsed <= BLOCKED_TIMEOUT_SECONDS + 10 )) ||
  fail "Private/metadata rejection batch exceeded its bounded window (${blocked_elapsed}s)."

printf '3/3 Running 10 concurrent real Scrape requests ...\n'
scrape_started_at=$SECONDS
run_concurrent_batch 'Concurrent real Scrape' "$SCRAPE_COUNT" run_scrape_request
scrape_elapsed=$((SECONDS - scrape_started_at))
(( scrape_elapsed <= SCRAPE_TIMEOUT_SECONDS + 15 )) ||
  fail "Concurrent Scrape batch exceeded its bounded window (${scrape_elapsed}s)."

printf 'All bounded stability checks passed (live %ss, blocked %ss, Scrape %ss).\n' \
  "$live_elapsed" "$blocked_elapsed" "$scrape_elapsed"
