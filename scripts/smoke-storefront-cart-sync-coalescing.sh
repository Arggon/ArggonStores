#!/bin/bash
# smoke-storefront-cart-sync-coalescing.sh
#
# Repeatable, in-repo smoke for the storefront cart-sync upsert budget
# (task-coalesce-storefront-cart-sync-upserts-on-add). Mirrors the CI flow that
# produced the 4-upserts-per-add evidence (StorefrontSignedInCheckoutTests):
# a signed-in customer loads the storefront, adds ONE product, opens the
# checkout and confirms the order.
#
# What it does:
#   1. Boots an ISOLATED stack on free ports (never the fixed 5000/8080):
#      a throwaway PostgreSQL container (postgres:17-alpine), the API
#      (dotnet run, AutoMigrate+SeedData on) and the Blazor WASM dev server.
#      Nothing outside this worktree is touched; the container and both
#      process groups are torn down on exit.
#   2. Drives headless Chromium through the real journey: /account/register
#      (UI, same as CI), fresh load of /storefront/principal, one add click,
#      checkout form, Pickup, confirm.
#   3. Counts POST /api/storefront/carts (cart upserts) for the whole journey
#      and asserts the coalescing contract: at most MAX_CART_UPSERTS upserts
#      per add-to-checkout journey (default 1 after the fix; override with
#      MAX_CART_UPSERTS to measure an older build), NO cart upsert still in
#      flight when the order POST left the browser, and the order completing
#      ("Pedido Creado"). Screenshots land in the evidence dir.
#   4. Prints PASS/FAIL and a JSON summary from the driver.
#
# Usage:
#   scripts/smoke-storefront-cart-sync-coalescing.sh
# Env overrides:
#   SMOKE_KEEP_STACK=1      keep the stack running after the run (for debugging)
#   SMOKE_EVIDENCE_DIR=...  screenshot destination (default: the in-repo dir above)
#   MAX_CART_UPSERTS=1      upsert budget the driver asserts (1 = fixed contract)
#   PLAYWRIGHT_CORE_PATH / PLAYWRIGHT_CHROMIUM_PATH  browser tooling overrides
#
# Requires: docker (running), dotnet 10 SDK, node (with the Playwright CLI
# installed via mise — see the driver for the playwright-core lookup).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(dirname "$SCRIPT_DIR")"
ITEM_ID="task-coalesce-storefront-cart-sync-upserts-on-add"
EVIDENCE_DIR="${SMOKE_EVIDENCE_DIR:-$ROOT/ArggonManager/docs/evidence/$ITEM_ID}"
LOG_DIR="$(mktemp -d /tmp/arggonstores-smoke-cart-sync-XXXXXX)"

API_PID=""; WEB_PID=""; PG_NAME=""; PG_PORT=""

GREEN='\033[0;32m'; RED='\033[0;31m'; YELLOW='\033[1;33m'; NC='\033[0m'
say()  { echo -e "${GREEN}[smoke]${NC} $*"; }
warn() { echo -e "${YELLOW}[smoke]${NC} $*"; }
die()  { echo -e "${RED}[smoke]${NC} $*" >&2; exit 1; }

teardown() {
  local status=$?
  if [[ "${SMOKE_KEEP_STACK:-0}" == "1" ]]; then
    warn "SMOKE_KEEP_STACK=1 — leaving the stack up (api pgid=$API_PID web pgid=$WEB_PID logs=$LOG_DIR container=$PG_NAME)"
    return 0
  fi
  [[ -n "$API_PID" ]] && kill -- "-$API_PID" 2>/dev/null || true
  [[ -n "$WEB_PID" ]] && kill -- "-$WEB_PID" 2>/dev/null || true
  if [[ -n "$PG_NAME" ]]; then
    docker rm -f "$PG_NAME" >/dev/null 2>&1 || true
  fi
  # Keep the server logs around for failed runs — they are the only record of
  # a 5xx the API answered during the run.
  if [[ $status -eq 0 ]]; then
    rm -rf "$LOG_DIR"
  else
    warn "Run failed — API/Web logs kept at $LOG_DIR"
  fi
  return 0
}
trap 'teardown' EXIT

free_port() {
  local port start=$1
  for ((port=start; port<start+200; port++)); do
    if ! ss -ltn 2>/dev/null | grep -q ":$port "; then
      echo "$port"; return 0
    fi
  done
  return 1
}

wait_for_url() {
  local url=$1 name=$2 timeout=${3:-240} i
  for ((i=0; i<timeout; i+=3)); do
    if curl -sf -o /dev/null --max-time 3 "$url"; then
      say "$name ready at $url (after ${i}s)"
      return 0
    fi
    for pid in "$API_PID" "$WEB_PID"; do
      if [[ -n "$pid" ]] && ! kill -0 "$pid" 2>/dev/null; then
        die "$name process group died during startup — see $LOG_DIR"
      fi
    done
    sleep 3
  done
  die "$name did not become ready at $url within ${timeout}s — see $LOG_DIR"
}

# ── preflight ─────────────────────────────────────────────────────────────────
docker info >/dev/null 2>&1 || die "Docker daemon not running (the smoke boots a throwaway PostgreSQL container)"
command -v node >/dev/null || die "node not on PATH"
command -v dotnet >/dev/null || die "dotnet not on PATH"

PG_IMAGE=""
for img in postgres:17-alpine postgres:17; do
  if docker image inspect "$img" >/dev/null 2>&1; then PG_IMAGE="$img"; break; fi
done
[[ -n "$PG_IMAGE" ]] || die "No local postgres image (postgres:17-alpine / postgres:17) — pull one first"

API_PORT="$(free_port 15400)" || die "No free API port"
WEB_PORT="$(free_port 18400)" || die "No free Web port"
PG_PORT="$(free_port 19400)"  || die "No free PostgreSQL port"
API_URL="http://localhost:$API_PORT"
WEB_URL="http://localhost:$WEB_PORT"

mkdir -p "$EVIDENCE_DIR"

# ── 1. PostgreSQL ─────────────────────────────────────────────────────────────
PG_NAME="arggonstores-smoke-cart-sync-pg-$$"
say "Starting throwaway PostgreSQL ($PG_IMAGE) on :$PG_PORT"
docker run -d --rm --name "$PG_NAME" \
  -p 127.0.0.1:$PG_PORT:5432 \
  -e POSTGRES_USER=smoke -e POSTGRES_PASSWORD=smoke -e POSTGRES_DB=stores \
  "$PG_IMAGE" >/dev/null
for i in $(seq 1 60); do
  if docker exec "$PG_NAME" pg_isready -U smoke -d stores >/dev/null 2>&1; then break; fi
  if [[ "$i" == 60 ]]; then die "PostgreSQL never became ready"; fi
  sleep 1
done
say "PostgreSQL ready"

# ── 2. API (migrates + seeds on boot, Development environment) ────────────────
# setsid gives each server its own process group, so teardown kills dotnet run
# AND its children (the exec'd app) in one shot.
say "Starting API on :$API_PORT (cold build can take a couple of minutes)"
cd "$ROOT"
# Plain-HTTP stack: the antiforgery cookie must not demand Secure (the AppHost
# sets the same override for its containers; default is Always, which 500s the
# /api/account antiforgery dance on http).
setsid env \
  ASPNETCORE_ENVIRONMENT=Development \
  ASPNETCORE_URLS="http://127.0.0.1:$API_PORT" \
  ARGGONSTORES_API_BASE_URL="$API_URL" \
  ConnectionStrings__DefaultConnection="Host=127.0.0.1;Port=$PG_PORT;Database=stores;Username=smoke;Password=smoke" \
  Database__AutoMigrate=true \
  Database__SeedData=true \
  SEED_DEFAULT_USERNAME=admin \
  SEED_DEFAULT_PASSWORD=admin123 \
  SEED_DEFAULT_ROLE=Manager \
  Antiforgery__CookieSecurePolicy=SameAsRequest \
  dotnet run --project src/api/ArggonStores.Api --no-launch-profile \
  >"$LOG_DIR/api.log" 2>&1 &
API_PID=$!
cd - >/dev/null

wait_for_url "$API_URL/health/ready" "API"

# ── 3. Blazor WASM dev server ─────────────────────────────────────────────────
say "Starting Blazor WASM on :$WEB_PORT"
cd "$ROOT"
setsid env \
  ASPNETCORE_ENVIRONMENT=Development \
  ASPNETCORE_URLS="http://127.0.0.1:$WEB_PORT" \
  dotnet run --project src/blazor/ArggonStores.Web --no-launch-profile \
  >"$LOG_DIR/web.log" 2>&1 &
WEB_PID=$!
cd - >/dev/null

wait_for_url "$WEB_URL/" "Web"

# ── 4. Browser journey: register -> add -> checkout, counting upserts ─────────
say "Driving the storefront add-to-checkout journey..."
if SMOKE_API_URL="$API_URL" \
   SMOKE_WEB_URL="$WEB_URL" \
   SMOKE_EVIDENCE_DIR="$EVIDENCE_DIR" \
   MAX_CART_UPSERTS="${MAX_CART_UPSERTS:-1}" \
   node "$SCRIPT_DIR/smoke-storefront-cart-sync-coalescing.mjs"; then
  say "Evidence written to ${EVIDENCE_DIR#$ROOT/}"
  say "PASS"
else
  die "FAIL"
fi
