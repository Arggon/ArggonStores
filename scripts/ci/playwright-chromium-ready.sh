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
# Usage: scripts/ci/playwright-chromium-ready.sh [--verify-libs] BROWSERS_JSON BROWSERS_PATH
set -uo pipefail
LDD="${PW_READY_LDD:-ldd}"   # overridable for hermetic tests
VERIFY=0; [ "${1:-}" = "--verify-libs" ] && { VERIFY=1; shift; }
json="${1:-}"; dir="${2:-}"
no() {
  if [ "$VERIFY" = 1 ]; then
    # strip '#', ';', ']' and newlines so the message can't inject logging commands
    echo "##vso[task.logissue type=error]Chromium not launchable: $(tr -d '#;]\r\n' <<<"${1:-unknown}"). Install the apt deps in the agent image (ado-agent-arggon:1, see runbook)."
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
bin="$dir/$shell_dir/chrome-headless-shell-linux64/chrome-headless-shell"
[ -x "$bin" ] || no "headless shell binary not found: $bin"
libs="$("$LDD" "$bin" 2>&1)" || no "ldd failed on $bin"
missing="$(grep 'not found' <<<"$libs")" && no "missing shared libraries: $(tr -s ' \t\n' ' ' <<<"$missing")"
if [ "$VERIFY" = 1 ]; then echo "chromium shared libraries: all resolve"; else echo "ready=true"; fi
