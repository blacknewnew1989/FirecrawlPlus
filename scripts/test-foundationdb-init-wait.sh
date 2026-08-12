#!/usr/bin/env bash
set -Eeuo pipefail

readonly TEST_SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly TEST_PREFIX="crawler-console-fdb-wait-test-$$"
readonly UP_SCRIPT="$TEST_SCRIPT_DIR/up.sh"

fail() {
  printf 'FoundationDB wait self-test failed: %s\n' "$*" >&2
  exit 1
}

cleanup() {
  local container_id

  for container_id in "${test_container_ids[@]:-}"; do
    if [[ -n "$container_id" ]] && docker container inspect "$container_id" >/dev/null 2>&1; then
      docker container stop "$container_id" >/dev/null 2>&1 || true
      docker container rm "$container_id" >/dev/null 2>&1 || true
    fi
  done
}
trap cleanup EXIT INT TERM

command -v docker >/dev/null 2>&1 ||
  fail "required command 'docker' was not found."
docker info >/dev/null 2>&1 ||
  fail "the Docker daemon is not available."
docker image inspect alpine:3.22 >/dev/null 2>&1 ||
  fail "alpine:3.22 is unavailable locally."
[[ -f "$UP_SCRIPT" ]] ||
  fail "$UP_SCRIPT is missing."

test_container_ids=()

# Source only the validation helpers; up.sh explicitly returns before startup
# when sourced, so this test cannot build or change the shared Compose stack.
# shellcheck source=up.sh
source "$UP_SCRIPT"

test_container_id=""
test_project_name="$TEST_PREFIX"
firecrawl_compose() {
  case "$*" in
    "ps --all --quiet foundationdb-init")
      printf '%s\n' "$test_container_id"
      ;;
    "config --format json")
      printf '{"name":"%s"}\n' "$test_project_name"
      ;;
    "ps --all foundationdb-init")
      docker ps --all --filter "id=$test_container_id"
      ;;
    "logs --tail 100 foundationdb-init")
      printf 'Isolated fixture exited non-zero.\n' >&2
      ;;
    *)
      fail "unexpected firecrawl_compose self-test invocation: $*"
      ;;
  esac
}

assert_wait_and_inspect() {
  local expected_exit_code="$1"
  local container_id="$2"
  local inspected_exit_code
  local inspected_state
  local wait_result

  wait_result="$(docker wait "$container_id")" ||
    fail "docker wait failed for the isolated fixture."
  [[ "$wait_result" == "$expected_exit_code" ]] ||
    fail "docker wait returned an unexpected exit code for the isolated fixture."
  inspected_state="$(docker inspect --format '{{.State.Status}}' "$container_id")"
  inspected_exit_code="$(docker inspect --format '{{.State.ExitCode}}' "$container_id")"
  [[ "$inspected_state" == "exited" && "$inspected_exit_code" == "$wait_result" ]] ||
    fail "docker wait and inspect disagreed for the isolated fixture."
}

success_container="$(docker run \
  --detach \
  --label com.docker.compose.project="$TEST_PREFIX" \
  --label com.docker.compose.service=foundationdb-init \
  --label com.docker.compose.container-number=1 \
  --label com.docker.compose.oneoff=False \
  alpine:3.22 sh -c 'exit 0')"
test_container_ids+=("$success_container")
assert_wait_and_inspect 0 "$success_container"
test_container_id="$success_container"
success_output="$(wait_for_foundationdb_init 2>&1)" ||
  fail "production wait helper rejected an already-exited zero fixture."
[[ "$success_output" == *'completed with exit code 0'* ]] ||
  fail "production wait helper did not report successful initialization."

failure_container="$(docker run \
  --detach \
  --label com.docker.compose.project="$TEST_PREFIX" \
  --label com.docker.compose.service=foundationdb-init \
  --label com.docker.compose.container-number=1 \
  --label com.docker.compose.oneoff=False \
  alpine:3.22 sh -c 'exit 23')"
test_container_ids+=("$failure_container")
assert_wait_and_inspect 23 "$failure_container"
test_container_id="$failure_container"
set +e
failure_output="$(wait_for_foundationdb_init 2>&1)"
failure_status="$?"
set -e
[[ "$failure_status" -ne 0 ]] ||
  fail "production wait helper accepted a non-zero fixture."
[[ "$failure_output" == *'must finish as Exited (0)'* ]] ||
  fail "production wait helper did not fail closed with the expected diagnostic."

printf 'FoundationDB wait self-test passed (already-exited 0 accepted; non-zero preserved).\n'
