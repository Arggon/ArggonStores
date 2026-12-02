#!/usr/bin/env bash










set -euo pipefail
: "${AZURE_RESOURCE_GROUP:?}" "${SPA_API_BASE:?}" "${POS_ORIGIN:?}" "${SWA_ORIGIN:?}"
RG="$AZURE_RESOURCE_GROUP"
OUT="${SPA_PUBLISH_DIR:-bin/publish/pos}"

echo "== Publish WASM POS"
dotnet publish src/blazor/ArggonStores.Web -c Release -o "$OUT"


jq -n --arg url "$SPA_API_BASE" '{ApiBaseUrl: $url, Features: {Marketplace: {Enabled: true}}}' \
  > "$OUT/wwwroot/appsettings.Production.json"


rm -f "$OUT/wwwroot/appsettings.Production.json.br" "$OUT/wwwroot/appsettings.Production.json.gz"

if [ "$POS_ORIGIN" != "$SWA_ORIGIN" ]; then
  scripts/deploy/set-canonical-origin.sh "$OUT/wwwroot" "$POS_ORIGIN" "${SWA_ORIGIN#https://}"
fi

echo "== Deploy WASM to Static Web Apps"
npm install -g @azure/static-web-apps-cli@2.0.10
token="$(az staticwebapp secrets list -n arggonstores-pos -g "$RG" --query "properties.apiKey" -o tsv)"
[ -n "$token" ] || { echo "SWA deployment token not found" >&2; exit 1; }



if [ "${TF_BUILD:-}" = True ]; then printf '##vso[task.setsecret]%s\n' "$token"; elif [ "${GITHUB_ACTIONS:-}" = "true" ]; then printf '::add-mask::%s\n' "$token"; fi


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


  curl -sf "$swa_host/" | grep -qF '<meta name="arggon-canonical-redirect" content="on" />' \
    || { echo "Canonical-host meta not served on the SWA host" >&2; exit 1; }



  echo "== Smoke test public origin"
  apex="${POS_ORIGIN%/}"
  curl -sf --compressed -H "Accept-Encoding: gzip" "$apex/appsettings.Production.json" \
    | jq -e . >/dev/null 2>&1 \
    || { echo "Public origin appsettings.Production.json is not valid JSON" >&2; exit 1; }
  apex_actual="$(curl -sf --compressed -H "Accept-Encoding: gzip" "$apex/appsettings.Production.json" | jq -r .ApiBaseUrl)"
  [ "$apex_actual" = "$expected" ] \
    || { echo "Public origin appsettings.ApiBaseUrl mismatch: expected $expected, got $apex_actual" >&2; exit 1; }
  curl -sf "$apex/" | grep -qF '<meta name="arggon-canonical-redirect" content="on" />' \
    || { echo "Canonical-host meta not served on the public origin" >&2; exit 1; }
  curl -sf "$apex/" | grep -q '<div id="app">' || { echo "Public origin root check failed" >&2; exit 1; }
fi





if [[ "$SPA_API_BASE" =~ ^(https://[A-Za-z0-9.-]+(:[0-9]{1,5})?)(/|$) ]]; then
  spa_api_origin="${BASH_REMATCH[1]}"
else
  echo "SPA_API_BASE must be an https origin (https://host[/path]), got: $SPA_API_BASE" >&2
  exit 1
fi
csp_host="${POS_ORIGIN%/}"
csp_headers="$(curl -sS --max-time 20 -D - -o /dev/null "$csp_host/" 2>/dev/null)" \
  || { echo "Could not read the served headers from $csp_host/ (CSP↔ApiBaseUrl gate)" >&2; exit 1; }
csp_line="$(printf '%s\n' "$csp_headers" | tr -d '\r' | grep -i '^content-security-policy:' | head -1 || true)"
[ -n "$csp_line" ] || { echo "No Content-Security-Policy served on $csp_host/ (CSP↔ApiBaseUrl gate)" >&2; exit 1; }
csp_connect="$(printf '%s\n' "$csp_line" | tr ';' '\n' | grep -i '^[[:space:]]*connect-src' | head -1 || true)"
[ -n "$csp_connect" ] \
  || { echo "The served CSP has no connect-src; $spa_api_origin would be blocked (CSP↔ApiBaseUrl gate)" >&2; exit 1; }
if printf '%s' "$csp_connect" | grep -Fq -- "$spa_api_origin"; then
  echo "CSP connect-src allows the SPA ApiBaseUrl origin $spa_api_origin"
else



  case "${spa_api_origin#https://}" in
    *.azurecontainerapps.io)
      if printf '%s' "$csp_connect" | grep -Fq -- 'https://*.azurecontainerapps.io'; then
        echo "##vso[task.logissue type=warning]CSP connect-src allows the SPA ApiBaseUrl origin $spa_api_origin only through https://*.azurecontainerapps.io; add the exact origin to staticwebapp.config.json before the wildcard drop."
      else
        echo "CSP connect-src does not allow the SPA ApiBaseUrl origin $spa_api_origin (CSP↔ApiBaseUrl gate)" >&2
        exit 1
      fi ;;
    *)
      echo "CSP connect-src does not allow the SPA ApiBaseUrl origin $spa_api_origin (CSP↔ApiBaseUrl gate)" >&2
      exit 1 ;;
  esac
fi




if [ "$POS_ORIGIN" = "https://arggonstores.com" ]; then
  echo "== Smoke test www -> apex"
  www_headers="$(curl -sSI --max-time 20 https://www.arggonstores.com/ 2>/dev/null || true)"
  www_code="$(printf '%s\n' "$www_headers" | tr -d '\r' | sed -n 's/^HTTP\/[^ ]* \([0-9][0-9][0-9]\).*/\1/p' | head -1)"
  www_location="$(printf '%s\n' "$www_headers" | tr -d '\r' | sed -n 's/^[Ll]ocation:[[:space:]]*//p' | head -1 | tr '[:upper:]' '[:lower:]')"
  if { [ "$www_code" = "301" ] || [ "$www_code" = "302" ]; } && [ "${www_location%/}" = "$POS_ORIGIN" ]; then
    echo "www.arggonstores.com redirects to $POS_ORIGIN (HTTP $www_code)"
  else
    echo "www.arggonstores.com must redirect (301/302) to $POS_ORIGIN; got HTTP ${www_code:-none}${www_location:+, location $www_location}. Fix the external www rule (Cloudflare) before the apex cutover." >&2
    exit 1
  fi
fi
echo "Storefront smoke test passed"
