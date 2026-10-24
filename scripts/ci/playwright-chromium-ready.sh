#!/usr/bin/env bash
# Is the exact chromium revision the built Playwright expects fully installed?
# Reads <build>/.playwright/package/browsers.json (chromium + chromium-headless-shell
# revisions) and checks <browsers_path>/chromium-<rev> and
# chromium_headless_shell-<rev> each carry INSTALLATION_COMPLETE (Playwright writes it
# only when a download finished), and that the headless shell's shared libraries all
# resolve (`ldd` reports no 'not found'; the apt deps from `install --with-deps` can be
# missing on a rebuilt agent image even when the browsers are cached). Prints `ready=true|false` and exits 0; anything
# unexpected (missing/garbled browsers.json, platform revisionOverrides) answers
# ready=false, so the caller installs. Used by the e2e job on every self-hosted agent
# (azure-pipelines.yml). Tests: scripts/tests/playwright-chromium-ready.test.sh
#
# --verify-libs (after the install step): fail fast instead. Exits 1 with a
# ##vso[task.logissue type=error] naming the unresolved libraries (e.g. libglib-2.0.so.0)
# or the missing binary, so e2e stops before 10+ minutes of opaque browser-launch failures.
#
# Usage: scripts/ci/playwright-chromium-ready.sh [--verify-libs] BROWSERS_JSON BROWSERS_PATH  (flag in any position; bad usage exits 2)
set -uo pipefail
LDD="${PW_READY_LDD:-ldd}"   # overridable for hermetic tests
usage() { echo "usage: $0 [--verify-libs] BROWSERS_JSON BROWSERS_PATH" >&2; exit 2; }
VERIFY=0; pos=()
for a in "$@"; do
  case "$a" in
    --verify-libs) VERIFY=1 ;;
    -*) echo "unknown option: $a" >&2; usage ;;
    *) pos+=("$a") ;;
  esac
done
[ "${#pos[@]}" -le 2 ] || usage
[ "$VERIFY" = 1 ] && [ "${#pos[@]}" -ne 2 ] && usage
json="${pos[0]:-}"; dir="${pos[1]:-}"
# no MESSAGE [libs]: not ready. In --verify-libs mode, fail with a hint that fits the cause:
# 'libs' (real unresolved .so files) -> apt deps in the agent image; anything else -> playwright install.
no() {
  if [ "$VERIFY" = 1 ]; then
    local hint="Run 'playwright install chromium' for this Playwright version"
    [ "${2:-}" = libs ] && hint="Install the Chromium apt deps in the agent image (ado-agent-arggon:1, see runbook)"
    # strip '#', ';', ']' and newlines so the message can't inject logging commands
    local msg; msg="$(tr -d '#;]\r\n' <<<"${1:-unknown}" | sed 's/[ .]*$//')"
    echo "##vso[task.logissue type=error]Chromium not launchable: $msg. $hint."
    exit 1
  fi
  echo "ready=false"; [ -n "${1:-}" ] && echo "reason: $1" >&2; exit 0; }
[ -f "$json" ] || no "browsers.json not found: $json"
[ -d "$dir" ] || no "browsers path not found: $dir"
revs="$(python3 - "$json" <<'PY' 2>/dev/null
import json, sys
d = json.load(open(sys.argv[1]))
by = {b["name"]: b for b in d.get("browsers", [])}
out = []
for name, folder in (("chromium", "chromium"), ("chromium-headless-shell", "chromium_headless_shell")):
    b = by.get(name)
    if not b or not str(b.get("revision", "")).isdigit() or b.get("revisionOverrides"):
        sys.exit(1)
    out.append(f"{folder}-{b['revision']}")
print("\n".join(out))
PY
)" || no "could not read chromium revisions from $json"
while read -r d; do
  [ "$VERIFY" = 1 ] || [ -f "$dir/$d/INSTALLATION_COMPLETE" ] || no "missing or incomplete: $dir/$d"
done <<<"$revs"
shell_dir="$(grep '^chromium_headless_shell-' <<<"$revs")"
# Binary location by architecture (#809): Playwright ships chrome-headless-shell-linux64 on
# x64 and chrome-headless-shell-linux-arm64 on arm64. If the expected folder is absent
# (layout change), accept exactly one chrome-headless-shell-*/chrome-headless-shell for the
# agent's OWN arch (x64: names without "arm64"; arm64: names with "arm64"). Unknown arch: no
# fallback, so ready=false and the caller does a full install.
# PW_READY_ARCH and PW_READY_LDD are test-only overrides (hermetic harness); CI never sets them.
# `uname -m` aliases are normalized: x86_64/amd64 -> x64, aarch64/arm64 -> arm64.
raw="${PW_READY_ARCH:-$(uname -m 2>/dev/null)}"
case "$raw" in
  x86_64|amd64) arch=x64; sub=chrome-headless-shell-linux64 ;;
  aarch64|arm64) arch=arm64; sub=chrome-headless-shell-linux-arm64 ;;
  *) no "unsupported architecture: ${raw:-unknown}" ;;
esac
bin="$dir/$shell_dir/$sub/chrome-headless-shell"
if [ ! -x "$bin" ]; then
  shopt -s nullglob; found=()
  for c in "$dir/$shell_dir"/chrome-headless-shell-*/chrome-headless-shell; do
    case "$sub:${c#"$dir/$shell_dir/"}" in
      *arm64:*arm64*/*) found+=("$c") ;;
      *linux64:*arm64*/*) ;;
      *linux64:*) found+=("$c") ;;
    esac
  done; shopt -u nullglob
  [ "${#found[@]}" -eq 1 ] || no "headless shell binary for $arch not found under $dir/$shell_dir (${#found[@]} candidates)"
  bin="${found[0]}"
fi
[ -x "$bin" ] || no "headless shell binary not executable: $bin"
command -v "$LDD" >/dev/null 2>&1 || no "ldd not available: $LDD"
libs="$("$LDD" "$bin" 2>&1)" || no "ldd failed on $bin"
missing="$(grep 'not found' <<<"$libs")" && no "missing shared libraries: $(awk '{print $1}' <<<"$missing" | paste -sd, - | sed 's/,/, /g')" libs
if [ "$VERIFY" = 1 ]; then echo "chromium shared libraries: all resolve"; else echo "ready=true"; fi
