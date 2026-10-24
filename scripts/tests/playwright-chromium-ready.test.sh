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
export PW_READY_ARCH=x86_64   # pin: the harness must not depend on the runner's arch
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

# #809 item 1: architecture and layout detection.
mvshell() { mv "$t/pw/chromium_headless_shell-1234/chrome-headless-shell-linux64" "$t/pw/chromium_headless_shell-1234/$1"; }
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done; mvshell chrome-headless-shell-linux-arm64
PW_READY_ARCH=aarch64 expect "arm64 agent: linux-arm64 folder found" ready=true
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done; mvshell chrome-headless-shell-linux-x64
expect "x64 agent, renamed layout: single candidate found by glob" ready=true
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
cp -r "$t/pw/chromium_headless_shell-1234/chrome-headless-shell-linux64" "$t/pw/chromium_headless_shell-1234/chrome-headless-shell-other"; mvshell chrome-headless-shell-new
expect "renamed layout with two candidates: fail closed" ready=false
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
PW_READY_ARCH=riscv64 expect "unknown arch with only an x64 dir: no fallback" ready=false
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done; mvshell chrome-headless-shell-linux-arm64
expect "x64 agent seeing only a linux-arm64 dir: fail closed" ready=false
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done; mvshell chrome-headless-shell-linux-arm64-v2
PW_READY_ARCH=aarch64 expect "arm64 agent, renamed arm64 layout: glob finds it" ready=true
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
PW_READY_ARCH=aarch64 expect "arm64 agent seeing only an x64 dir: fail closed" ready=false

# uname -m spellings, via a stub uname on PATH (no PW_READY_ARCH override).
mkdir -p "$t/bin"
uname_as() { printf '#!/bin/sh\necho %s\n' "$1" >"$t/bin/uname"; chmod +x "$t/bin/uname"; }
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
uname_as amd64; PATH="$t/bin:$PATH" PW_READY_ARCH= expect "uname -m amd64 means x64" ready=true
uname_as x86_64; PATH="$t/bin:$PATH" PW_READY_ARCH= expect "uname -m x86_64 means x64" ready=true
mvshell chrome-headless-shell-linux-arm64
uname_as arm64; PATH="$t/bin:$PATH" PW_READY_ARCH= expect "uname -m arm64 means arm64" ready=true
uname_as aarch64; PATH="$t/bin:$PATH" PW_READY_ARCH= expect "uname -m aarch64 means arm64" ready=true
uname_as riscv64; PATH="$t/bin:$PATH" PW_READY_ARCH= expect "uname -m riscv64: unsupported, full install" ready=false

# #809 item 2: ldd failing or missing.
printf '#!/bin/sh\necho "not a dynamic executable" >&2\nexit 1\n' >"$t/bad-ldd"; chmod +x "$t/bad-ldd"
reset; mkjson 1234 1234; mkdir_c chromium-1234 done; mkdir_c chromium_headless_shell-1234 done
PW_READY_LDD="$t/bad-ldd" expect "ldd exits non-zero" ready=false
PW_READY_LDD="$t/no-such-ldd" expect "ldd not installed" ready=false

# Regression (QA on build 188): the pipeline step runs the checker under `set -euo
# pipefail` inside $(...). A not-ready verdict must exit 0 so the step stays green
# and the install step runs; only a genuinely broken checker may fail the step.
step() { bash -c 'set -euo pipefail; v="$("$0" "$1" "$2")"; echo "$v"' "$sut" "$@" 2>/dev/null; }
reset; mkjson 1234 1234; mkdir_c chromium-1248 done; mkdir_c chromium_headless_shell-1248 done
if got="$(step "$t/b.json" "$t/pw")" && [ "$got" = ready=false ]; then pass=$((pass+1)); echo "ok   not-ready under set -e: exit 0, ready=false"; else fail=$((fail+1)); echo "FAIL not-ready under set -e: rc/verdict '$got'"; fi
reset
if got="$(step "$t/nope.json" "$t/pw")" && [ "$got" = ready=false ]; then pass=$((pass+1)); echo "ok   missing json under set -e: exit 0, ready=false"; else fail=$((fail+1)); echo "FAIL missing json under set -e: '$got'"; fi

echo; echo "playwright-chromium-ready: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
