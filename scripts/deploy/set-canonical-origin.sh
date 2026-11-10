#!/usr/bin/env bash
# Turn on the canonical-host redirect in the published SPA (domain step 1, docs/runbooks/public-origin.md).
#   scripts/deploy/set-canonical-origin.sh <wwwroot> <public-origin> <swa-default-host>
#   scripts/deploy/set-canonical-origin.sh --check <public-origin> <swa-default-host>
#     (pre-deploy: only compares against the source canonical-host.js, changes nothing)
# Called by deploy-prod.sh only when PUBLIC_ORIGIN is set. Per the Security ruling the redirect
# target and source host are HARD-CODED in wwwroot/js/canonical-host.js; the meta tag is only an
# on/off switch. This script therefore refuses (exit 1) unless <public-origin> and
# <swa-default-host> equal those constants, so the switch can never send users somewhere the
# deploy didn't intend. It also fails unless the empty switch is present exactly once, and it
# removes index.html's pre-compressed variants (SWA would serve those stale copies).
set -euo pipefail
check_only=0
if [ "${1:-}" = "--check" ]; then
  check_only=1; root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)/src/blazor/ArggonStores.Web/wwwroot"
else
  root="${1:?wwwroot}"
fi
origin="${2:?public origin}"; from="${3:?SWA default host}"
index="$root/index.html"; js="$root/js/canonical-host.js"
[ -f "$js" ] || { echo "set-canonical-origin: $js not found" >&2; exit 1; }
js_origin="$(sed -n "s/^[[:space:]]*var PUBLIC_ORIGIN = '\([^']*\)';.*/\1/p" "$js" | tr -d '\r')"
js_host="$(sed -n "s/^[[:space:]]*var SWA_DEFAULT_HOST = '\([^']*\)';.*/\1/p" "$js" | tr -d '\r')"
if [ "$origin" != "$js_origin" ] || [ "$from" != "$js_host" ]; then
  echo "set-canonical-origin: canonical-host.js redirects $js_host -> $js_origin (hard-coded), but this deploy has SWA host '$from' and PUBLIC_ORIGIN '$origin'. Change the constants in canonical-host.js (Security review) or fix PUBLIC_ORIGIN." >&2
  exit 1
fi
if [ "$check_only" = 1 ]; then echo "Canonical host redirect matches: $from -> $origin"; exit 0; fi
[ -f "$index" ] || { echo "set-canonical-origin: $index not found" >&2; exit 1; }
placeholder='<meta name="arggon-canonical-redirect" content="" />'
count="$({ grep -oF -- "$placeholder" "$index" || true; } | wc -l | tr -d " ")"
[ "$count" = 1 ] || { echo "set-canonical-origin: expected the empty canonical-redirect switch exactly once in $index, found $count" >&2; exit 1; }
filled='<meta name="arggon-canonical-redirect" content="on" />'
tmp="$(mktemp)"
awk -v p="$placeholder" -v r="$filled" '{ i = index($0, p); if (i) { $0 = substr($0, 1, i - 1) r substr($0, i + length(p)) } print }' "$index" > "$tmp"
cat "$tmp" > "$index"; rm -f "$tmp"
grep -qF -- "$filled" "$index" || { echo "set-canonical-origin: replacement failed" >&2; exit 1; }
rm -f "$index.br" "$index.gz"
echo "Canonical host redirect on: $from -> $origin"
