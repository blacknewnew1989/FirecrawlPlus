#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"
readonly NGINX_CONFIG="$ROOT_DIR/infra/frontend-nginx.conf"
readonly NGINX_IMAGE="nginx:1.29-alpine"
readonly CLIENT_IMAGE="alpine:3.22"
readonly TEST_PREFIX="crawler-console-gateway-test-$$"
readonly TEST_NETWORK="$TEST_PREFIX-net"
readonly GATEWAY_CONTAINER="$TEST_PREFIX-gateway"
readonly BACKEND_CONTAINER="$TEST_PREFIX-backend"

fail() {
  printf 'Nginx gateway self-test failed: %s\n' "$*" >&2
  exit 1
}

cleanup() {
  local container_name

  for container_name in "$GATEWAY_CONTAINER" "$BACKEND_CONTAINER"; do
    if docker container inspect "$container_name" >/dev/null 2>&1; then
      docker container rm --force "$container_name" >/dev/null 2>&1 || true
    fi
  done
  if docker network inspect "$TEST_NETWORK" >/dev/null 2>&1; then
    docker network rm "$TEST_NETWORK" >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT INT TERM

command -v docker >/dev/null 2>&1 ||
  fail "required command 'docker' was not found."
docker info >/dev/null 2>&1 ||
  fail "the Docker daemon is not available."
[[ -f "$NGINX_CONFIG" ]] ||
  fail "$NGINX_CONFIG is missing."
docker image inspect "$NGINX_IMAGE" >/dev/null 2>&1 ||
  fail "$NGINX_IMAGE is unavailable locally. Build the frontend image first."
docker image inspect "$CLIENT_IMAGE" >/dev/null 2>&1 ||
  fail "$CLIENT_IMAGE is unavailable locally. Pull it before running this self-test."

docker network create "$TEST_NETWORK" >/dev/null

start_gateway() {
  docker run \
    --rm \
    --detach \
    --name "$GATEWAY_CONTAINER" \
    --network "$TEST_NETWORK" \
    --network-alias gateway \
    --volume "$NGINX_CONFIG:/tmp/crawler-console-nginx.conf:ro" \
    --entrypoint sh \
    "$NGINX_IMAGE" \
    -c 'cp /tmp/crawler-console-nginx.conf /etc/nginx/conf.d/default.conf && exec nginx -g "daemon off;"' >/dev/null
  docker exec "$GATEWAY_CONTAINER" nginx -t >/dev/null 2>&1 ||
    fail "the gateway configuration failed validation."
}

stop_container() {
  local container_name="$1"

  if docker container inspect "$container_name" >/dev/null 2>&1; then
    # `docker stop` may return before a `--rm` container name is released.
    # Remove this exact disposable fixture synchronously so the next probe can
    # reuse its stable DNS alias without racing Docker's asynchronous cleanup.
    docker container rm --force "$container_name" >/dev/null
  fi
}

start_backend() {
  local command="$1"

  stop_container "$BACKEND_CONTAINER"
  docker run \
    --rm \
    --detach \
    --name "$BACKEND_CONTAINER" \
    --network "$TEST_NETWORK" \
    --network-alias backend \
    "$CLIENT_IMAGE" \
    sh -c "$command" >/dev/null
}

raw_api_request() {
  docker exec "$GATEWAY_CONTAINER" curl \
    --silent \
    --show-error \
    --include \
    --max-time 325 \
    http://127.0.0.1/api/health
}

assert_gateway_error() {
  local label="$1"
  local response

  response="$(raw_api_request)" ||
    fail "$label request could not be completed."
  [[ "$response" == *"HTTP/1.1 503"* ]] ||
    fail "$label did not return HTTP 503."
  [[ "$response" == *"Content-Type: application/json"* ]] ||
    fail "$label did not return application/json."
  [[ "$response" == *'"code":"BACKEND_UNAVAILABLE"'* ]] ||
    fail "$label did not return BACKEND_UNAVAILABLE."
  [[ "$response" =~ \"traceId\":\"[0-9a-f]{32}\" ]] ||
    fail "$label did not include a non-empty Nginx request ID."
  [[ "$response" != *'<html'* ]] ||
    fail "$label returned an HTML error page."
}

assert_backend_status_preserved() {
  local status_code="$1"
  local response

  start_backend "while true; do { printf '%s\\r\\n' 'HTTP/1.1 $status_code Backend Response' 'Content-Type: application/json' 'Connection: close' '' '{\"marker\":\"backend-json-$status_code\"}'; } | nc -l -p 8080; done"
  response="$(raw_api_request)" ||
    fail "Backend JSON $status_code request could not be completed."
  [[ "$response" == *"HTTP/1.1 $status_code"* ]] ||
    fail "Backend-generated $status_code status was not preserved."
  [[ "$response" == *"\"marker\":\"backend-json-$status_code\""* ]] ||
    fail "Backend-generated $status_code JSON body was not preserved."
  [[ "$response" != *'"code":"BACKEND_UNAVAILABLE"'* ]] ||
    fail "Backend-generated $status_code was incorrectly rewritten."
}

# Let Nginx resolve the Backend, then stop it. The very first request after the
# stop must already be JSON, covering the production container-stop race.
start_backend 'sleep 300'
start_gateway
stop_container "$BACKEND_CONTAINER"
assert_gateway_error "first connection-failure probe"
assert_gateway_error "second connection-failure probe"

# Accept a connection and close it without a response to exercise reset/empty
# upstream handling. Nginx generates a 502 which must be normalized.
start_backend "while true; do nc -l -p 8080 < /dev/null; done"
assert_gateway_error "upstream connection-reset probe"

# Send a syntactically invalid status line to exercise invalid-header handling.
start_backend "while true; do { printf 'HTTP/1.1 200 OK\\r\\nBad Header\\r\\n\\r\\n'; } | nc -l -p 8080; done"
assert_gateway_error "upstream invalid-header probe"

# Use a short read timeout only in this isolated gateway instance, then reload.
# This exercises timeout normalization without imposing a five-minute test.
docker exec "$GATEWAY_CONTAINER" sh -c \
  "sed 's/proxy_read_timeout 320s;/proxy_read_timeout 1s;/' /etc/nginx/conf.d/default.conf > /etc/nginx/conf.d/short-timeout.conf && mv /etc/nginx/conf.d/short-timeout.conf /etc/nginx/conf.d/default.conf"
docker exec "$GATEWAY_CONTAINER" nginx -t >/dev/null 2>&1 ||
  fail "the short-timeout test configuration failed validation."
docker exec "$GATEWAY_CONTAINER" nginx -s reload >/dev/null 2>&1 ||
  fail "the short-timeout test configuration could not be reloaded."
start_backend "while true; do nc -l -p 8080 -e sleep 5; done"
assert_gateway_error "upstream read-timeout probe"

# Backend-generated JSON gateway statuses are valid application responses and
# must never be conflated with Nginx's own proxy failures.
assert_backend_status_preserved 502
assert_backend_status_preserved 503
assert_backend_status_preserved 504

printf 'Nginx gateway self-test passed (first/error/reset/timeout/invalid-header normalized; Backend JSON 502/503/504 preserved).\n'
