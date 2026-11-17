#!/usr/bin/env bash
# Behaviour tests for scripts/ci/e2e-trace-mode.sh
# (task-e2e-record-playwright-traces-only-when-a-run-fails). Hermetic: bash + mktemp.
set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
script="$root/scripts/ci/e2e-trace-mode.sh"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

pass=0; fail=0
check() { # name expected actual
  if [ "$2" = "$3" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want '$2', got '$3'"; fi
}

marker="$tmp/agent-temp/e2e-trace-on-retry-1"
check "first attempt records nothing" 0 "$(bash "$script" "$marker")"
[ -f "$marker" ] && { pass=$((pass + 1)); echo "ok   first attempt leaves the retry marker"; } \
  || { fail=$((fail + 1)); echo "FAIL first attempt leaves the retry marker"; }

check "retry after the marker records traces" 1 "$(bash "$script" "$marker")"

requested="$tmp/agent-temp/requested-marker"
check "manual E2E_TRACE=1 records traces" 1 "$(E2E_TRACE_REQUESTED=1 bash "$script" "$requested")"
[ ! -f "$requested" ] && { pass=$((pass + 1)); echo "ok   manual override does not consume the retry marker"; } \
  || { fail=$((fail + 1)); echo "FAIL manual override does not consume the retry marker"; }

check "E2E_TRACE=0 is the default" 0 "$(E2E_TRACE_REQUESTED=0 bash "$script" "$tmp/agent-temp/zero")"
check "unknown override value falls through to marker logic" 0 "$(E2E_TRACE_REQUESTED=maybe bash "$script" "$tmp/agent-temp/unknown")"

echo
echo "e2e-trace-mode: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
