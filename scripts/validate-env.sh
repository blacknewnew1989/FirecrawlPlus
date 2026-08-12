#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"

fail() {
  printf 'Environment validation failed: %s\n' "$*" >&2
  exit 1
}

usage() {
  printf 'Usage: %s [--fix-permissions] [ENV_FILE]\n' "$0"
  printf 'Validates POSTGRES_PASSWORD without printing it. ENV_FILE defaults to the repository .env.\n'
}

file_mode() {
  local path="$1"

  case "$(uname -s)" in
    Darwin)
      stat -f '%Lp' "$path"
      ;;
    *)
      stat -c '%a' "$path"
      ;;
  esac
}

fix_permissions=false
env_file=""
for argument in "$@"; do
  case "$argument" in
    --fix-permissions)
      fix_permissions=true
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    --*)
      usage >&2
      fail "unknown option '$argument'."
      ;;
    *)
      [[ -z "$env_file" ]] || {
        usage >&2
        fail "only one ENV_FILE may be provided."
      }
      env_file="$argument"
      ;;
  esac
done

[[ -n "$env_file" ]] || env_file="$ROOT_DIR/.env"
[[ -f "$env_file" ]] ||
  fail "the environment file is missing at $env_file. Create it from .env.example and set POSTGRES_PASSWORD."

mode="$(file_mode "$env_file")" ||
  fail "permissions could not be inspected for $env_file."
if [[ "$mode" != "600" ]]; then
  if [[ "$fix_permissions" == "true" ]]; then
    chmod 600 "$env_file" ||
      fail "permissions for $env_file could not be tightened to 0600."
    mode="$(file_mode "$env_file")" ||
      fail "permissions could not be re-inspected for $env_file."
    [[ "$mode" == "600" ]] ||
      fail "permissions for $env_file are still wider than 0600."
    printf 'Environment file permissions were safely tightened to 0600.\n'
  else
    fail "permissions for $env_file must be 0600. Run this validator with --fix-permissions."
  fi
fi

password_definition_count="$(awk '
  index($0, "POSTGRES_PASSWORD=") == 1 { count += 1 }
  END { print count + 0 }
' "$env_file")"
[[ "$password_definition_count" == "1" ]] ||
  fail "POSTGRES_PASSWORD must be defined exactly once in $env_file."

postgres_password="$(awk '
  index($0, "POSTGRES_PASSWORD=") == 1 {
    value = substr($0, length("POSTGRES_PASSWORD=") + 1)
  }
  END { print value }
' "$env_file")"
postgres_password="${postgres_password%$'\r'}"

# Docker Compose accepts matching single or double quotes in env files. Strip
# those delimiters so quoted weak values cannot bypass the checks below.
if (( ${#postgres_password} >= 2 )); then
  first_character="${postgres_password:0:1}"
  last_character="${postgres_password: -1}"
  if [[ "$first_character" == '"' && "$last_character" == '"' ]] ||
     [[ "$first_character" == "'" && "$last_character" == "'" ]]; then
    postgres_password="${postgres_password:1:${#postgres_password}-2}"
  fi
fi

case "$postgres_password" in
  "")
    fail "POSTGRES_PASSWORD is empty; set a random value in $env_file."
    ;;
  postgres)
    fail "POSTGRES_PASSWORD uses a forbidden default; replace it in $env_file."
    ;;
  change-me-to-a-long-random-password)
    fail "POSTGRES_PASSWORD still uses the explanatory placeholder; replace it in $env_file."
    ;;
esac

(( ${#postgres_password} >= 24 )) ||
  fail "POSTGRES_PASSWORD is shorter than 24 characters; replace it in $env_file."

# Deliberately report only the classification, never the actual secret.
printf 'Environment safety check passed: POSTGRES_PASSWORD is non-placeholder and length-compliant; permissions are 0600.\n'
