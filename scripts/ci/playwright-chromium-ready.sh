#!/usr/bin/env bash
















set -uo pipefail
LDD="${PW_READY_LDD:-ldd}"   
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


no() {
  if [ "$VERIFY" = 1 ]; then
    local hint="Run 'playwright install chromium' for this Playwright version"
    [ "${2:-}" = libs ] && hint="Install the Chromium apt deps in the agent image (ado-agent-arggon:1, see runbook)"
    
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
