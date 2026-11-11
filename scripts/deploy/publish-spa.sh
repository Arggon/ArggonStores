#!/usr/bin/env bash
# Publish the WASM POS (SPA) to the Static Web App and smoke the storefront. Moved out of
# deploy-prod.sh so every path publishes it the same way: an off deploy, a labeled run with
# apiTrafficShift, and the pipeline cutover (apiRevisionRollout=cutover), always after the API
# traffic shift (Architect: nothing user-facing changes during a hold). Runs only inside the deploy
# job (deployProd), so the SPA is built by that pipeline run from its own commit.
# Inputs (env, non-secret): AZURE_RESOURCE_GROUP, SPA_API_BASE (the SPA's ApiBaseUrl, with the
# trailing slash), POS_ORIGIN and SWA_ORIGIN (https origins; when they differ the canonical-host
# redirect is switched on, #1267 B1). Optional SPA_PUBLISH_DIR (default bin/publish/pos; test seam).
# Run from the repo root of the commit being released. The SWA deployment token is read here, never
# echoed and never passed on a command line.
set -euo pipefail
: "${AZURE_RESOURCE_GROUP:?}" "${SPA_API_BASE:?}" "${POS_ORIGIN:?}" "${SWA_ORIGIN:?}"
RG="$AZURE_RESOURCE_GROUP"
OUT="${SPA_PUBLISH_DIR:-bin/publish/pos}"

echo "== Publish WASM POS"
dotnet publish src/blazor/ArggonStores.Web -c Release -o "$OUT"
# The SPA calls the API on its public base URL: the custom domain when configured (step 2),
# else the Container App FQDN.
jq -n --arg url "$SPA_API_BASE" '{ApiBaseUrl: $url, Features: {Marketplace: {Enabled: true}}}' \
  > "$OUT/wwwroot/appsettings.Production.json"
# dotnet publish pre-compresses wwwroot from the committed placeholder; SWA would
# serve those stale .br/.gz variants.
rm -f "$OUT/wwwroot/appsettings.Production.json.br" "$OUT/wwwroot/appsettings.Production.json.gz"
# Canonical host redirect (#1267 B1): only with PUBLIC_ORIGIN set (deploy-prod.sh gate passed).
if [ "$POS_ORIGIN" != "$SWA_ORIGIN" ]; then
  scripts/deploy/set-canonical-origin.sh "$OUT/wwwroot" "$POS_ORIGIN" "${SWA_ORIGIN#https://}"
fi

echo "== Deploy WASM to Static Web Apps"
npm install -g @azure/static-web-apps-cli@2.0.10
token="$(az staticwebapp secrets list -n arggonstores-pos -g "$RG" --query "properties.apiKey" -o tsv)"
[ -n "$token" ] || { echo "SWA deployment token not found" >&2; exit 1; }
# Security N3: register the token as a secret right after it is fetched, so Azure Pipelines masks it
# in every later log line (e.g. a future verbose flag). The agent consumes this logging command and
# does not print it; outside a pipeline nothing is written.
if [ "${TF_BUILD:-}" = True ]; then printf '##vso[task.setsecret]%s\n' "$token"; fi
# Security S7: the token goes to the SWA CLI through its environment (SWA_CLI_DEPLOYMENT_TOKEN), never
# argv, so it is not in the process list.
SWA_CLI_DEPLOYMENT_TOKEN="$token" swa deploy "$OUT/wwwroot" --env production
unset token

echo "== Smoke test storefront over HTTPS"
swa_host="${SWA_ORIGIN%/}"; expected="$SPA_API_BASE"
for _ in $(seq 1 18); do
  if [ "$(curl -sf --compressed -H "Accept-Encoding: gzip" "$swa_host/appsettings.json" 2>/dev/null | jq -r . 2>/dev/null)" = "{}" ] \
     && [ "$(curl -sf --compressed -H "Accept-Encoding: gzip" "$swa_host/appsettings.Production.json" 2>/dev/null | jq -r .ApiBaseUrl 2>/dev/null)" = "$expected" ]; then break; fi
  sleep 5
done
curl -sf --compressed -H "Accept-Encoding: gzip" "$swa_host/appsettings.json" | jq -e . >/dev/null || { echo "base appsettings.json is not valid JSON" >&2; exit 1; }
actual="$(curl -sf --compressed -H "Accept-Encoding: gzip" "$swa_host/appsettings.Production.json" | jq -r .ApiBaseUrl)"
[ "$actual" = "$expected" ] || { echo "appsettings.ApiBaseUrl mismatch: expected $expected, got $actual" >&2; exit 1; }
curl -sf "$swa_host/" | grep -q '<div id="app">' || { echo "Storefront root check failed" >&2; exit 1; }
curl -sf "$swa_host/_framework/blazor.webassembly.js" -o /dev/null
curl -sf -o /dev/null "$swa_host/login"
if [ "$POS_ORIGIN" != "$SWA_ORIGIN" ]; then
  # The SWA host now serves the redirect switch on (the redirect itself is client-side), and the
  # public origin serves the same SPA.
  curl -sf "$swa_host/" | grep -qF '<meta name="arggon-canonical-redirect" content="on" />' \
    || { echo "Canonical-host meta not served on the SWA host" >&2; exit 1; }
  curl -sf "$POS_ORIGIN/" | grep -q '<div id="app">' || { echo "Public origin root check failed" >&2; exit 1; }
fi
echo "Storefront smoke test passed"
