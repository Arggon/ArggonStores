#!/usr/bin/env bash
# Is the exact chromium revision the built Playwright expects fully installed?
# Reads <build>/.playwright/package/browsers.json (chromium + chromium-headless-shell
# revisions) and checks <browsers_path>/chromium-<rev> and
# chromium_headless_shell-<rev> each carry INSTALLATION_COMPLETE (Playwright writes it
# only when a download finished). Prints `ready=true|false` and exits 0; anything
# unexpected (missing/garbled browsers.json, platform revisionOverrides) answers
# ready=false, so the caller installs. Used by the e2e job on arggon-box
# (azure-pipelines.yml). Tests: scripts/tests/playwright-chromium-ready.test.sh
#
# Usage: scripts/ci/playwright-chromium-ready.sh BROWSERS_JSON BROWSERS_PATH
set -uo pipefail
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
echo "ready=true"
