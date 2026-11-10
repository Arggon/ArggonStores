#!/usr/bin/env bash
# Fill the canonical-host meta tag in the published SPA (domain step 1, docs/runbooks/public-origin.md).
#   scripts/deploy/set-canonical-origin.sh <wwwroot> <public-origin> <redirect-from-host>
# Called by deploy-prod.sh only when PUBLIC_ORIGIN is set; wwwroot/js/canonical-host.js then
# sends visitors on <redirect-from-host> (the SWA default host) to <public-origin> before Blazor
# boots. Fails (exit 1) unless the committed placeholder is present exactly once, so a template
# change can't silently disable the redirect. Removes index.html's pre-compressed variants
# (SWA would serve those stale copies, same as appsettings.Production.json).
set -euo pipefail
root="${1:?wwwroot}"; origin="${2:?public origin}"; from="${3:?redirect-from host}"
[[ "$origin" =~ ^https://[a-z0-9]([a-z0-9.-]*[a-z0-9])?(:[0-9]{1,5})?$ ]] || { echo "set-canonical-origin: invalid public origin '$origin'" >&2; exit 1; }
[[ "$from" =~ ^[a-z0-9]([a-z0-9.-]*[a-z0-9])?$ ]] || { echo "set-canonical-origin: invalid redirect-from host '$from'" >&2; exit 1; }
[ "https://$from" != "$origin" ] || { echo "set-canonical-origin: redirect-from host equals the public origin" >&2; exit 1; }
index="$root/index.html"
[ -f "$index" ] || { echo "set-canonical-origin: $index not found" >&2; exit 1; }
placeholder='<meta name="arggon-canonical-origin" content="" data-redirect-from="" />'
count="$({ grep -oF -- "$placeholder" "$index" || true; } | wc -l | tr -d " ")"
[ "$count" = 1 ] || { echo "set-canonical-origin: expected the empty canonical-origin meta exactly once in $index, found $count" >&2; exit 1; }
filled="<meta name=\"arggon-canonical-origin\" content=\"$origin\" data-redirect-from=\"$from\" />"
tmp="$(mktemp)"
awk -v p="$placeholder" -v r="$filled" '{ i = index($0, p); if (i) { $0 = substr($0, 1, i - 1) r substr($0, i + length(p)) } print }' "$index" > "$tmp"
cat "$tmp" > "$index"; rm -f "$tmp"
grep -qF -- "$filled" "$index" || { echo "set-canonical-origin: replacement failed" >&2; exit 1; }
rm -f "$index.br" "$index.gz"
echo "Canonical host: $from -> $origin"
