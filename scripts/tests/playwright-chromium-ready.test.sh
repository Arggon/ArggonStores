#!/usr/bin/env bash
# Behaviour tests for scripts/ci/playwright-chromium-ready.sh. Hermetic: bash +
# python3 + a temp dir, no network. Run: scripts/tests/playwright-chromium-ready.test.sh
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
sut="$root/scripts/ci/playwright-chromium-ready.sh"
pass=0; fail=0
t="$(mktemp -d)"; trap 'rm -rf "$t"' EXIT
mkjson() { printf '{"browsers":[{"name":"chromium","revision":"%s"},{"name":"chromium-headless-shell","revision":"%s"%s}]}' "$1" "$2" "${3:-}" >"$t/b.json"; }
mkdir_c() { mkdir -p "$t/pw/$1"; [ "${2:-}" = done ] && touch "$t/pw/$1/INSTALLATION_COMPLETE"
  case "$1" in chromium_headless_shell-*) mkdir -p "$t/pw/$1/chrome-headless-shell-linux64"
    printf '#!/bin/sh\n' >"$t/pw/$1/chrome-headless-shell-linux64/chrome-headless-shell"
    chmod +x "$t/pw/$1/chrome-headless-shell-linux64/chrome-headless-shell";; esac; return 0; }
# Fake ldd (hermetic): prints $t/ldd.out, so a test can simulate missing libraries.
printf '#!/bin/sh\ncat "%s/ldd.out"\n' "$t" >"$t/fake-ldd"; chmod +x "$t/fake-ldd"; export PW_READY_LDD="$t/fake-ldd"
ldd_ok() { printf '\tlibc.so.6 => /lib/x86_64-linux-gnu/libc.so.6 (0x0)\n' >"$t/ldd.out"; }
ldd_ok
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
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
printf '\tlibglib-2.0.so.0 => not found\n\tlibc.so.6 => /lib/libc.so.6 (0x0)\n' >"$t/ldd.out"
expect "browsers complete but a shared library is missing (no apt deps)" ready=false
ldd_ok
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
rm "$t/pw/chromium_headless_shell-1234/chrome-headless-shell-linux64/chrome-headless-shell"
expect "headless shell binary missing" ready=false
reset; mkjson 1234 1234
expect "missing browsers path" ready=false "$t/b.json" "$t/nope"

# Regression (QA on build 188): the pipeline step runs the checker under `set -euo
# pipefail` inside $(...). A not-ready verdict must exit 0 so the step stays green
# and the install step runs; only a genuinely broken checker may fail the step.
step() { bash -c 'set -euo pipefail; v="$("$0" "$1" "$2")"; echo "$v"' "$sut" "$@" 2>/dev/null; }
reset; mkjson 1234 1234; mkdir_c chromium-1248 done; mkdir_c chromium_headless_shell-1248 done
if got="$(step "$t/b.json" "$t/pw")" && [ "$got" = ready=false ]; then pass=$((pass+1)); echo "ok   not-ready under set -e: exit 0, ready=false"; else fail=$((fail+1)); echo "FAIL not-ready under set -e: rc/verdict '$got'"; fi
reset
if got="$(step "$t/nope.json" "$t/pw")" && [ "$got" = ready=false ]; then pass=$((pass+1)); echo "ok   missing json under set -e: exit 0, ready=false"; else fail=$((fail+1)); echo "FAIL missing json under set -e: '$got'"; fi

# --verify-libs (post-install fail-fast): exit 1 + ##vso logissue naming the missing lib.
verify() { bash "$sut" --verify-libs "$t/b.json" "$t/pw" 2>/dev/null; }
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
printf '\tlibglib-2.0.so.0 => not found\n' >"$t/ldd.out"
if got="$(verify)"; then fail=$((fail+1)); echo "FAIL verify-libs missing lib: exit 0"
elif grep -q '^##vso\[task.logissue type=error\].*libglib-2.0.so.0' <<<"$got" && [ "$(grep -c '##vso' <<<"$got")" = 1 ]; then pass=$((pass+1)); echo "ok   verify-libs missing lib: exit 1 + logissue"
else fail=$((fail+1)); echo "FAIL verify-libs missing lib: '$got'"; fi
printf '\tlibx.so => not found ##vso[task.setvariable variable=X]1\n' >"$t/ldd.out"
if got="$(verify)"; then fail=$((fail+1)); echo "FAIL verify-libs injection: exit 0"
elif [ "$(grep -o '##vso' <<<"$got" | wc -l)" = 1 ] && ! grep -q 'setvariable' <<<"$(grep -o '##vso\[[a-z.]*' <<<"$got")"; then pass=$((pass+1)); echo "ok   verify-libs escapes injected ##vso"
else fail=$((fail+1)); echo "FAIL verify-libs injection: '$got'"; fi
ldd_ok
if got="$(verify)" && ! grep -q '##vso' <<<"$got"; then pass=$((pass+1)); echo "ok   verify-libs all resolve: exit 0"; else fail=$((fail+1)); echo "FAIL verify-libs ok: '$got'"; fi
rm "$t/pw/chromium_headless_shell-1234/chrome-headless-shell-linux64/chrome-headless-shell"
if verify >/dev/null; then fail=$((fail+1)); echo "FAIL verify-libs no binary: exit 0"; else pass=$((pass+1)); echo "ok   verify-libs no binary: exit 1"; fi

# QA notes on #873: cause-specific hint, clean message, strict flag parsing.
full() { reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done; }
full; printf '\tlibglib-2.0.so.0 => not found\n\tlibnss3.so => not found\n' >"$t/ldd.out"; got="$(verify)"
ok_if() { if eval "$2"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL $1: '$got'"; fi; }
ok_if "missing libs: apt hint, clean list, no double space or ' .'" '[ "$got" = "##vso[task.logissue type=error]Chromium not launchable: missing shared libraries: libglib-2.0.so.0, libnss3.so. Install the Chromium apt deps in the agent image (ado-agent-arggon:1, see runbook)." ]'
ldd_ok; rm "$t/pw/chromium_headless_shell-1234/chrome-headless-shell-linux64/chrome-headless-shell"; got="$(verify)"
ok_if "missing binary: playwright install hint, no apt" 'grep -q "playwright install" <<<"$got" && ! grep -q apt <<<"$got"'
full; got="$(bash "$sut" --verify-libs "$t/b.json" "$t/nope" 2>/dev/null)"
ok_if "missing browsers path: playwright install hint" 'grep -q "playwright install" <<<"$got" && ! grep -q apt <<<"$got"'
full; echo 'not json' >"$t/b.json"; got="$(verify)"
ok_if "bad browsers.json: playwright install hint" 'grep -q "playwright install" <<<"$got" && ! grep -q apt <<<"$got"'
ok_if "no double spaces or ' .' in any message" '! grep -q "  \| \." <<<"$got"'
full; got="$(bash "$sut" "$t/b.json" "$t/pw" --verify-libs 2>/dev/null)"
ok_if "--verify-libs after the paths works" '[ "$got" = "chromium shared libraries: all resolve" ]'
for bad in --verify-libs=1 --bogus -v; do bash "$sut" $bad "$t/b.json" "$t/pw" >/dev/null 2>"$t/err"; rc=$?
  got="$(cat "$t/err")"; ok_if "flag $bad: exit 2 + usage" '[ $rc = 2 ] && grep -q "^usage:" "$t/err"'; done
bash "$sut" --verify-libs "$t/b.json" >/dev/null 2>"$t/err"; rc=$?; got="$(cat "$t/err")"
ok_if "--verify-libs with one path: exit 2 + usage" '[ $rc = 2 ] && grep -q "^usage:" "$t/err"'
bash "$sut" --verify-libs >/dev/null 2>"$t/err"; rc=$?; got="$(cat "$t/err")"
ok_if "--verify-libs with no paths: exit 2 + usage" '[ $rc = 2 ] && grep -q "^usage:" "$t/err"'
bash "$sut" a b c >/dev/null 2>&1; rc=$?; got=$rc
ok_if "three positionals: exit 2" '[ $rc = 2 ]'

echo; echo "playwright-chromium-ready: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
