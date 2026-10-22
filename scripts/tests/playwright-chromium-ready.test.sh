#!/usr/bin/env bash
# Behaviour tests for scripts/ci/playwright-chromium-ready.sh. Hermetic: bash +
# python3 + a temp dir, no network. Run: scripts/tests/playwright-chromium-ready.test.sh
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
sut="$root/scripts/ci/playwright-chromium-ready.sh"
pass=0; fail=0
t="$(mktemp -d)"; trap 'rm -rf "$t"' EXIT
mkjson() { printf '{"browsers":[{"name":"chromium","revision":"%s"},{"name":"chromium-headless-shell","revision":"%s"%s}]}' "$1" "$2" "${3:-}" >"$t/b.json"; }
mkdir_c() { mkdir -p "$t/pw/$1"; [ "${2:-}" = done ] && touch "$t/pw/$1/INSTALLATION_COMPLETE"; return 0; }
expect() { local name="$1" want="$2" got; got="$(bash "$sut" "${3:-$t/b.json}" "${4:-$t/pw}" 2>/dev/null)"
  if [ "$got" = "$want" ]; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL $name: want $want, got $got"; fi; }
reset() { rm -rf "$t/pw" "$t/b.json"; mkdir -p "$t/pw"; }

reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
expect "exact revision, both complete" ready=true
reset; mkjson 1234 1234; mkdir_c chromium-1248 done; mkdir_c chromium_headless_shell-1248 done
expect "only an older/other revision present (upgrade)" ready=false
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234
expect "headless shell without INSTALLATION_COMPLETE (partial)" ready=false
reset; mkjson 1234 1234; mkdir_c chromium-1234; mkdir_c chromium_headless_shell-1234 done
expect "chromium without INSTALLATION_COMPLETE (partial)" ready=false
reset; mkjson 1234 1234; mkdir_c chromium-1234 done
expect "headless shell missing" ready=false
reset; mkjson 1234 1234 ',"revisionOverrides":{"mac12":"1000"}'; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
expect "revisionOverrides present: fail closed" ready=false
reset; echo 'not json' >"$t/b.json"
expect "garbled browsers.json" ready=false
reset
expect "missing browsers.json" ready=false "$t/nope.json"
reset; mkjson 1234 1234
expect "missing browsers path" ready=false "$t/b.json" "$t/nope"

echo; echo "playwright-chromium-ready: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
