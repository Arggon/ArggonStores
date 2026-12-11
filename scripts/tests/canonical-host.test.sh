#!/usr/bin/env bash
set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
command -v node >/dev/null 2>&1 || { echo "canonical-host: node is required" >&2; exit 1; }
out="$(node "$root/scripts/tests/canonical-host.check.js" "$root/src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js" 2>&1)"
rc=$?
echo "$out"
if grep -qiE 'azurestaticapps|SWA_DEFAULT_HOST' "$root/src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js"; then
  echo "FAIL canonical-host: the retired Static Web Apps default host is back" >&2
  rc=1
fi
[ "$rc" = 0 ] && echo "canonical-host: ok" || echo "canonical-host: FAILED"
exit "$rc"
