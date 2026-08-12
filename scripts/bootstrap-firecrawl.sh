#!/usr/bin/env bash
set -Eeuo pipefail

readonly SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
readonly ROOT_DIR="$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)"
readonly FIRECRAWL_REPOSITORY="https://github.com/firecrawl/firecrawl.git"
readonly REQUIRED_FIRECRAWL_VERSION="v2.11.162"
readonly REQUIRED_FIRECRAWL_COMMIT="7666c1f9ae8720a6bba271e0f60b6a217f8a5210"
readonly VENDOR_PARENT="$ROOT_DIR/.vendor"
readonly FIRECRAWL_DIR="$VENDOR_PARENT/firecrawl"
readonly SHARED_NETWORK="crawler-console-net"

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

require_command git "Install Git from https://git-scm.com/downloads."
require_command docker "Install Docker Desktop or Docker Engine with Compose v2."
docker compose version >/dev/null 2>&1 ||
  fail "Docker Compose v2 is required. Install the Docker Compose plugin and retry."
docker info >/dev/null 2>&1 ||
  fail "The Docker daemon is not available. Start Docker and retry."

requested_version="${FIRECRAWL_VERSION:-$REQUIRED_FIRECRAWL_VERSION}"
if [[ "$requested_version" != "$REQUIRED_FIRECRAWL_VERSION" ]]; then
  fail "This project is pinned to $REQUIRED_FIRECRAWL_VERSION; received FIRECRAWL_VERSION=$requested_version."
fi

mkdir -p -- "$VENDOR_PARENT"

if [[ -e "$FIRECRAWL_DIR" && ! -d "$FIRECRAWL_DIR/.git" ]]; then
  fail "$FIRECRAWL_DIR already exists but is not a Git checkout. Move it aside and retry."
fi

if [[ ! -d "$FIRECRAWL_DIR/.git" ]]; then
  printf 'Cloning Firecrawl %s into %s ...\n' "$REQUIRED_FIRECRAWL_VERSION" "$FIRECRAWL_DIR"
  git clone \
    --branch "$REQUIRED_FIRECRAWL_VERSION" \
    --depth 1 \
    --no-checkout \
    --single-branch \
    "$FIRECRAWL_REPOSITORY" \
    "$FIRECRAWL_DIR"
  git -C "$FIRECRAWL_DIR" -c advice.detachedHead=false checkout --detach "$REQUIRED_FIRECRAWL_VERSION"
fi

origin_url="$(git -C "$FIRECRAWL_DIR" remote get-url origin 2>/dev/null || true)"
case "$origin_url" in
  https://github.com/firecrawl/firecrawl.git|git@github.com:firecrawl/firecrawl.git)
    ;;
  *)
    fail "Unexpected Firecrawl origin '$origin_url'. Expected the official $FIRECRAWL_REPOSITORY repository."
    ;;
esac

if ! git -C "$FIRECRAWL_DIR" rev-parse --verify --quiet "refs/tags/$REQUIRED_FIRECRAWL_VERSION" >/dev/null; then
  printf 'Fetching missing Firecrawl tag %s ...\n' "$REQUIRED_FIRECRAWL_VERSION"
  git -C "$FIRECRAWL_DIR" fetch --depth 1 origin "refs/tags/$REQUIRED_FIRECRAWL_VERSION:refs/tags/$REQUIRED_FIRECRAWL_VERSION"
fi

expected_commit="$(git -C "$FIRECRAWL_DIR" rev-list -n 1 "$REQUIRED_FIRECRAWL_VERSION")"
current_commit="$(git -C "$FIRECRAWL_DIR" rev-parse HEAD)"
if [[ "$expected_commit" != "$REQUIRED_FIRECRAWL_COMMIT" ]]; then
  fail "Tag $REQUIRED_FIRECRAWL_VERSION resolved to unexpected commit $expected_commit; expected $REQUIRED_FIRECRAWL_COMMIT."
fi

if [[ "$current_commit" != "$expected_commit" ]]; then
  if [[ -n "$(git -C "$FIRECRAWL_DIR" status --porcelain)" ]]; then
    fail "Firecrawl has local changes and is not at $REQUIRED_FIRECRAWL_VERSION. Refusing to overwrite it."
  fi
  printf 'Switching clean Firecrawl checkout to %s ...\n' "$REQUIRED_FIRECRAWL_VERSION"
  git -C "$FIRECRAWL_DIR" -c advice.detachedHead=false checkout --detach "$REQUIRED_FIRECRAWL_VERSION"
fi

if [[ -n "$(git -C "$FIRECRAWL_DIR" status --porcelain)" ]]; then
  fail "Firecrawl contains local changes. Upstream source must remain unmodified."
fi

[[ -f "$FIRECRAWL_DIR/docker-compose.yaml" ]] ||
  fail "Pinned Firecrawl checkout does not contain docker-compose.yaml."

if ! docker compose -f "$FIRECRAWL_DIR/docker-compose.yaml" config --services 2>/dev/null | grep -qx 'api'; then
  fail "Pinned Firecrawl Compose file does not define the expected 'api' service."
fi

if [[ ! -f "$FIRECRAWL_DIR/.env" ]]; then
  env_seed="$ROOT_DIR/.env"
  [[ -f "$env_seed" ]] || env_seed="$ROOT_DIR/.env.example"
  [[ -f "$env_seed" ]] || fail "Neither .env nor .env.example exists at the repository root."
  cp -- "$env_seed" "$FIRECRAWL_DIR/.env"
  printf 'Created %s from %s.\n' "$FIRECRAWL_DIR/.env" "$env_seed"
else
  printf 'Keeping existing %s unchanged.\n' "$FIRECRAWL_DIR/.env"
fi

if ! docker network inspect "$SHARED_NETWORK" >/dev/null 2>&1; then
  docker network create "$SHARED_NETWORK" >/dev/null
  printf 'Created Docker network %s.\n' "$SHARED_NETWORK"
else
  printf 'Docker network %s already exists.\n' "$SHARED_NETWORK"
fi

current_commit="$(git -C "$FIRECRAWL_DIR" rev-parse HEAD)"
printf 'Firecrawl %s is ready at commit %s.\n' "$REQUIRED_FIRECRAWL_VERSION" "$current_commit"
