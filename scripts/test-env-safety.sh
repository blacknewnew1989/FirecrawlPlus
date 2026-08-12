#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly VALIDATOR="$SCRIPT_DIR/validate-env.sh"

fail() {
  printf 'Environment validator self-test failed: %s\n' "$*" >&2
  exit 1
}

command -v mktemp >/dev/null 2>&1 ||
  fail "required command 'mktemp' was not found."
[[ -x "$VALIDATOR" ]] ||
  fail "$VALIDATOR is missing or not executable."

test_dir="$(mktemp -d "${TMPDIR:-/tmp}/crawler-console-env-test.XXXXXX")"
cleanup() {
  [[ -n "${test_dir:-}" && -d "$test_dir" ]] && rm -rf -- "$test_dir"
}
trap cleanup EXIT

write_fixture() {
  local value="$1"
  local path="$2"
  printf 'POSTGRES_PASSWORD=%s\n' "$value" >"$path"
  chmod 600 "$path"
}

assert_rejected() {
  local label="$1"
  local value="$2"
  local path="$test_dir/rejected-$fixture_counter.env"
  local output

  fixture_counter=$((fixture_counter + 1))

  write_fixture "$value" "$path"
  if output="$($VALIDATOR "$path" 2>&1)"; then
    fail "$label was accepted."
  fi
  if [[ -n "$value" && "$output" == *"$value"* ]]; then
    fail "$label was echoed in validator output."
  fi
}

fixture_counter=0
missing_output=""
if missing_output="$($VALIDATOR "$test_dir/missing.env" 2>&1)"; then
  fail "a missing environment file was accepted."
fi

assert_rejected empty ""
assert_rejected postgres postgres
assert_rejected placeholder change-me-to-a-long-random-password
assert_rejected short too-short-password
assert_rejected quoted-placeholder '"change-me-to-a-long-random-password"'

strong_value="0123456789abcdef0123456789abcdef"
strong_path="$test_dir/strong.env"
write_fixture "$strong_value" "$strong_path"
strong_output="$($VALIDATOR "$strong_path" 2>&1)" ||
  fail "a compliant value with 0600 permissions was rejected."
[[ "$strong_output" != *"$strong_value"* ]] ||
  fail "the compliant value was echoed in validator output."

chmod 644 "$strong_path"
permission_output=""
if permission_output="$($VALIDATOR "$strong_path" 2>&1)"; then
  fail "permissions wider than 0600 were accepted without --fix-permissions."
fi
[[ "$permission_output" != *"$strong_value"* ]] ||
  fail "the compliant value was echoed in a permissions error."

fix_output="$($VALIDATOR --fix-permissions "$strong_path" 2>&1)" ||
  fail "--fix-permissions did not safely repair the fixture."
[[ "$fix_output" != *"$strong_value"* ]] ||
  fail "the compliant value was echoed while repairing permissions."
$VALIDATOR "$strong_path" >/dev/null ||
  fail "the repaired fixture did not pass a second validation."

printf 'Environment validator self-test passed (weak values rejected, secrets not echoed, permissions idempotent).\n'
