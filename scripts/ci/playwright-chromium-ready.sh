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
# Usage: scripts/ci/playwright-chromium-ready.sh BROWSERS_JSON BROWSERS_PATH
set -uo pipefail
LDD="${PW_READY_LDD:-ldd}"   # overridable for hermetic tests
json="${1:-}"; dir="${2:-}"
no() { echo "ready=false"; [ -n "${1:-}" ] && echo "reason: $1" >&2; exit 0; }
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
  [ -f "$dir/$d/INSTALLATION_COMPLETE" ] || no "missing or incomplete: $dir/$d"
done <<<"$revs"
shell_dir="$(grep '^chromium_headless_shell-' <<<"$revs")"
# Binary location by architecture (#809): Playwright ships chrome-headless-shell-linux64 on
# x64 and chrome-headless-shell-linux-arm64 on arm64. If the expected folder is absent
# (layout change), accept exactly one chrome-headless-shell-*/chrome-headless-shell.
case "${PW_READY_ARCH:-$(uname -m)}" in
  x86_64|amd64) sub=chrome-headless-shell-linux64 ;;
  aarch64|arm64) sub=chrome-headless-shell-linux-arm64 ;;
  *) sub="" ;;
esac
bin="$dir/$shell_dir/$sub/chrome-headless-shell"
if [ -z "$sub" ] || [ ! -x "$bin" ]; then
  shopt -s nullglob; found=("$dir/$shell_dir"/chrome-headless-shell-*/chrome-headless-shell); shopt -u nullglob
  [ "${#found[@]}" -eq 1 ] || no "headless shell binary not found under $dir/$shell_dir (${#found[@]} candidates)"
  bin="${found[0]}"
fi
[ -x "$bin" ] || no "headless shell binary not executable: $bin"
command -v "$LDD" >/dev/null 2>&1 || no "ldd not available: $LDD"
libs="$("$LDD" "$bin" 2>&1)" || no "ldd failed on $bin"
missing="$(grep 'not found' <<<"$libs")" && no "missing shared libraries: $(tr -s ' \t\n' ' ' <<<"$missing")"
echo "ready=true"
