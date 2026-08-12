#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly BASE_URL="${E2E_BASE_URL:-http://127.0.0.1:8088}"
readonly SCRAPE_TARGET="${E2E_SCRAPE_URL:-https://example.com}"
readonly MAP_TARGET="${E2E_MAP_URL:-https://docs.firecrawl.dev}"
readonly CRAWL_TARGET="${E2E_CRAWL_URL:-https://docs.firecrawl.dev}"
readonly REQUEST_TIMEOUT_SECONDS="${E2E_REQUEST_TIMEOUT_SECONDS:-100}"
readonly CRAWL_TIMEOUT_SECONDS="${E2E_CRAWL_TIMEOUT_SECONDS:-240}"
readonly REQUIRE_CRAWL_COMPLETED="${E2E_REQUIRE_CRAWL_COMPLETED:-true}"

fail() {
  printf 'API E2E failed: %s\n' "$*" >&2
  exit 1
}

require_command() {
  local command_name="$1"
  command -v "$command_name" >/dev/null 2>&1 ||
    fail "Required command '$command_name' was not found."
}

require_positive_integer() {
  local name="$1"
  local value="$2"
  [[ "$value" =~ ^[0-9]+$ ]] && (( value > 0 )) ||
    fail "$name must be a positive integer; received '$value'."
}

require_command curl
require_command dd
require_command jq
require_command mktemp
require_positive_integer E2E_REQUEST_TIMEOUT_SECONDS "$REQUEST_TIMEOUT_SECONDS"
require_positive_integer E2E_CRAWL_TIMEOUT_SECONDS "$CRAWL_TIMEOUT_SECONDS"
[[ "$REQUIRE_CRAWL_COMPLETED" == "true" || "$REQUIRE_CRAWL_COMPLETED" == "false" ]] ||
  fail "E2E_REQUIRE_CRAWL_COMPLETED must be true or false."

tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/crawler-console-e2e.XXXXXX")"
cleanup() {
  [[ -n "${tmp_dir:-}" && -d "$tmp_dir" ]] && rm -rf -- "$tmp_dir"
}
trap cleanup EXIT

HTTP_STATUS=""
http_request() {
  local method="$1"
  local path="$2"
  local output_file="$3"
  local payload="${4:-}"
  local url="${BASE_URL%/}${path}"

  if [[ -n "$payload" ]]; then
    HTTP_STATUS="$(curl \
      --silent \
      --show-error \
      --connect-timeout 10 \
      --max-time "$REQUEST_TIMEOUT_SECONDS" \
      --request "$method" \
      --header 'Accept: application/json' \
      --header 'Content-Type: application/json' \
      --data "$payload" \
      --dump-header "$output_file.headers" \
      --output "$output_file" \
      --write-out '%{http_code}' \
      "$url")" || fail "Request to $url could not be completed."
  else
    HTTP_STATUS="$(curl \
      --silent \
      --show-error \
      --connect-timeout 10 \
      --max-time "$REQUEST_TIMEOUT_SECONDS" \
      --request "$method" \
      --header 'Accept: application/json' \
      --dump-header "$output_file.headers" \
      --output "$output_file" \
      --write-out '%{http_code}' \
      "$url")" || fail "Request to $url could not be completed."
  fi
}

http_request_with_content_type() {
  local method="$1"
  local path="$2"
  local output_file="$3"
  local content_type="$4"
  local payload="$5"
  local url="${BASE_URL%/}${path}"

  HTTP_STATUS="$(curl \
    --silent \
    --show-error \
    --connect-timeout 10 \
    --max-time "$REQUEST_TIMEOUT_SECONDS" \
    --request "$method" \
    --header 'Accept: application/json' \
    --header "Content-Type: $content_type" \
    --data-binary "$payload" \
    --dump-header "$output_file.headers" \
    --output "$output_file" \
    --write-out '%{http_code}' \
    "$url")" || fail "Request to $url could not be completed."
}

http_request_chunked_file() {
  local method="$1"
  local path="$2"
  local output_file="$3"
  local input_file="$4"
  local url="${BASE_URL%/}${path}"

  HTTP_STATUS="$(curl \
    --silent \
    --show-error \
    --connect-timeout 10 \
    --max-time "$REQUEST_TIMEOUT_SECONDS" \
    --request "$method" \
    --header 'Accept: application/json' \
    --header 'Content-Type: application/json' \
    --header 'Transfer-Encoding: chunked' \
    --data-binary "@$input_file" \
    --dump-header "$output_file.headers" \
    --output "$output_file" \
    --write-out '%{http_code}' \
    "$url")" || fail "Chunked request to $url could not be completed."
}

show_response() {
  local file="$1"
  jq -c . "$file" >&2 2>/dev/null || sed -n '1,20p' "$file" >&2
}

assert_2xx() {
  local label="$1"
  local file="$2"
  if [[ ! "$HTTP_STATUS" =~ ^2[0-9][0-9]$ ]]; then
    printf '%s returned HTTP %s.\n' "$label" "$HTTP_STATUS" >&2
    show_response "$file"
    fail "$label did not succeed."
  fi
}

assert_json_content_type() {
  local label="$1"
  local file="$2"
  grep -Eiq '^Content-Type:[[:space:]]*application/json([;[:space:]]|$)' "$file.headers" || {
    show_response "$file"
    fail "$label did not return application/json."
  }
}

assert_error() {
  local expected_status="$1"
  local expected_code="$2"
  local file="$3"
  [[ "$HTTP_STATUS" == "$expected_status" ]] || {
    show_response "$file"
    fail "Expected HTTP $expected_status/$expected_code, received HTTP $HTTP_STATUS."
  }
  assert_json_content_type "$expected_code error" "$file"
  jq -e \
    --arg code "$expected_code" \
    '.success == false
      and .error.code == $code
      and (.error.message | type == "string" and length > 0)
      and (.error.traceId | type == "string" and length > 0)' \
    "$file" >/dev/null || {
      show_response "$file"
      fail "Error response did not match the unified error contract."
    }
  if grep -Eiq '<html|backend:8080|firecrawl-api:3002|connect\(\) failed|stack trace' "$file"; then
    fail "$expected_code error leaked HTML or an internal diagnostic."
  fi
}

printf 'API E2E target: %s\n' "$BASE_URL"

printf '1/8 Checking the UI entry and backend liveness ...\n'
ui_response="$tmp_dir/ui.html"
http_request GET / "$ui_response"
assert_2xx "UI entry" "$ui_response"
grep -q '<div id="root"></div>' "$ui_response" ||
  fail "UI entry did not contain the React root element."

live_response="$tmp_dir/live.json"
http_request GET /api/health/live "$live_response"
assert_2xx "Backend liveness" "$live_response"
assert_json_content_type "Backend liveness" "$live_response"
jq -e '.success == true and .data.status == "ok"' "$live_response" >/dev/null ||
  fail "Backend liveness response did not match the OpenAPI contract."

printf '2/8 Checking Firecrawl health through the Backend ...\n'
health_response="$tmp_dir/health.json"
http_request GET /api/health "$health_response"
assert_2xx "Backend health" "$health_response"
assert_json_content_type "Backend health" "$health_response"
jq -e '.success == true
  and .data.api == "ok"
  and .data.firecrawl == "ok"
  and .data.firecrawlVersion == "v2.11.162"
  and (.data.checkedAt | type == "string" and length > 0)' \
  "$health_response" >/dev/null || {
    show_response "$health_response"
    fail "Backend health did not report the pinned Firecrawl as available."
  }

printf '3/8 Checking private-address rejection and input limits ...\n'
private_response="$tmp_dir/private-url.json"
http_request \
  POST \
  /api/scrape \
  "$private_response" \
  '{"url":"http://127.0.0.1","formats":["markdown"],"onlyMainContent":true,"timeoutMs":5000,"maxAgeMs":0}'
assert_error 403 URL_NOT_ALLOWED "$private_response"

limit_response="$tmp_dir/crawl-limit.json"
limit_payload="$(jq -cn --arg url "$CRAWL_TARGET" '{
  url: $url,
  limit: 501,
  maxDiscoveryDepth: 1,
  maxConcurrency: 1,
  includePaths: [],
  excludePaths: [],
  onlyMainContent: true
}')"
http_request POST /api/crawls "$limit_response" "$limit_payload"
assert_error 400 VALIDATION_ERROR "$limit_response"

printf '4/8 Checking framework and proxy-facing API error contracts ...\n'
not_found_response="$tmp_dir/not-found.json"
http_request GET /api/not-found "$not_found_response"
assert_error 404 NOT_FOUND "$not_found_response"

method_response="$tmp_dir/method-not-allowed.json"
http_request GET /api/scrape "$method_response"
assert_error 405 METHOD_NOT_ALLOWED "$method_response"

media_type_response="$tmp_dir/unsupported-media-type.json"
http_request_with_content_type \
  POST \
  /api/scrape \
  "$media_type_response" \
  text/plain \
  '{"url":"https://example.com"}'
assert_error 415 UNSUPPORTED_MEDIA_TYPE "$media_type_response"

oversize_body="$tmp_dir/oversize-body.bin"
dd if=/dev/zero of="$oversize_body" bs=65537 count=1 2>/dev/null
oversize_response="$tmp_dir/oversize.json"
http_request_chunked_file POST /api/scrape "$oversize_response" "$oversize_body"
assert_error 413 VALIDATION_ERROR "$oversize_response"

printf '5/8 Running a real Scrape request ...\n'
scrape_response="$tmp_dir/scrape.json"
scrape_payload="$(jq -cn --arg url "$SCRAPE_TARGET" '{
  url: $url,
  formats: ["markdown", "html", "links"],
  onlyMainContent: true,
  timeoutMs: 60000,
  maxAgeMs: 0
}')"
http_request POST /api/scrape "$scrape_response" "$scrape_payload"
assert_2xx "Scrape" "$scrape_response"
assert_json_content_type "Scrape" "$scrape_response"
jq -e '.success == true
  and (.data.markdown | type == "string" and length > 0)
  and (.data.links | type == "array")
  and (.data.metadata.sourceUrl | type == "string" and length > 0)' \
  "$scrape_response" >/dev/null || {
    show_response "$scrape_response"
    fail "Scrape did not return a non-empty normalized Markdown document."
  }
printf 'Scrape returned %s Markdown characters.\n' \
  "$(jq -r '.data.markdown | length' "$scrape_response")"

printf '6/8 Running a real Map request ...\n'
map_response="$tmp_dir/map.json"
map_payload="$(jq -cn --arg url "$MAP_TARGET" '{url: $url, search: null, limit: 10}')"
http_request POST /api/map "$map_response" "$map_payload"
assert_2xx "Map" "$map_response"
assert_json_content_type "Map" "$map_response"
jq -e '.success == true
  and (.data.links | type == "array" and length > 0)
  and all(.data.links[]; (.url | type == "string" and length > 0))
  and (.data.count | type == "number" and . > 0)
  and .data.count == (.data.links | length)' \
  "$map_response" >/dev/null || {
    show_response "$map_response"
    fail "Map response did not contain a non-empty normalized link array and matching count."
  }
printf 'Map returned %s link(s).\n' "$(jq -r '.data.count' "$map_response")"

printf '7/8 Starting a real Crawl with an explicit ten-page limit ...\n'
crawl_start_response="$tmp_dir/crawl-start.json"
crawl_payload="$(jq -cn --arg url "$CRAWL_TARGET" '{
  url: $url,
  limit: 10,
  maxDiscoveryDepth: 1,
  maxConcurrency: 2,
  includePaths: [],
  excludePaths: [],
  onlyMainContent: true
}')"
http_request POST /api/crawls "$crawl_start_response" "$crawl_payload"
assert_2xx "Crawl start" "$crawl_start_response"
assert_json_content_type "Crawl start" "$crawl_start_response"
jq -e '.success == true
  and (.data.id | type == "string" and length > 0)
  and .data.statusUrl == ("/api/crawls/" + .data.id)' \
  "$crawl_start_response" >/dev/null || {
    show_response "$crawl_start_response"
    fail "Crawl start response did not contain a normalized job ID and status URL."
  }
crawl_id="$(jq -r '.data.id' "$crawl_start_response")"
[[ "$crawl_id" =~ ^[A-Za-z0-9_-]{1,128}$ ]] ||
  fail "Crawl job ID '$crawl_id' cannot be used with the contracted status route."

printf '8/8 Polling Crawl to an explicit terminal state ...\n'
crawl_status_response="$tmp_dir/crawl-status.json"
crawl_deadline=$((SECONDS + CRAWL_TIMEOUT_SECONDS))
last_status="queued"
while (( SECONDS < crawl_deadline )); do
  http_request GET "/api/crawls/$crawl_id" "$crawl_status_response"
  assert_2xx "Crawl status" "$crawl_status_response"
  assert_json_content_type "Crawl status" "$crawl_status_response"
  jq -e \
    --arg id "$crawl_id" \
    '.success == true
      and .data.id == $id
      and (.data.status | IN("queued", "scraping", "completed", "failed", "cancelled"))
      and (.data.total | type == "number" and . >= 0)
      and (.data.completed | type == "number" and . >= 0)
      and (.data.pages | type == "array")' \
    "$crawl_status_response" >/dev/null || {
      show_response "$crawl_status_response"
      fail "Crawl status response did not match the OpenAPI contract."
    }

  last_status="$(jq -r '.data.status' "$crawl_status_response")"
  case "$last_status" in
    completed)
      completed_pages="$(jq -r '.data.completed' "$crawl_status_response")"
      (( completed_pages > 0 && completed_pages <= 10 )) ||
        fail "Crawl completed $completed_pages pages even though the request limit was 10."
      jq -e '
        (.data.pages | type == "array" and length > 0 and length <= 10)
        and any(.data.pages[]; (.markdown | type == "string" and length > 0))
      ' "$crawl_status_response" >/dev/null ||
        fail "Crawl did not return 1-10 pages with at least one non-empty Markdown result."
      printf 'Crawl completed with %s page(s) and respected limit=10.\n' "$completed_pages"
      printf '\nAll API E2E checks passed.\n'
      exit 0
      ;;
    failed|cancelled)
      crawl_error="$(jq -r '.data.error // empty' "$crawl_status_response")"
      [[ -n "$crawl_error" ]] ||
        fail "Crawl ended as '$last_status' without a readable diagnostic."
      if [[ "$REQUIRE_CRAWL_COMPLETED" == "true" ]]; then
        fail "Crawl ended as '$last_status': $crawl_error"
      fi
      printf 'Crawl reached explicit terminal status %s: %s\n' "$last_status" "$crawl_error"
      printf 'Target/upstream failure was accepted because E2E_REQUIRE_CRAWL_COMPLETED=false.\n'
      printf '\nAll API E2E checks passed with an explicit Crawl target diagnostic.\n'
      exit 0
      ;;
    queued|scraping)
      printf 'Crawl %s: %s (%s/%s)\n' \
        "$crawl_id" \
        "$last_status" \
        "$(jq -r '.data.completed' "$crawl_status_response")" \
        "$(jq -r '.data.total' "$crawl_status_response")"
      ;;
  esac
  sleep 2
done

fail "Crawl job $crawl_id did not reach a terminal state within ${CRAWL_TIMEOUT_SECONDS}s (last status: $last_status)."
