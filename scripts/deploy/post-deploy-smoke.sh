#!/usr/bin/env bash
set -euo pipefail
set +x
CURL="${CURL:-curl}"
ROLLBACK_HINT="The new version is already live: if it must not stay, roll back with the rollback mode of deploy.yml (stack.sh rollback) before staging anything else."

err() { echo "$* $ROLLBACK_HINT" >&2; exit 1; }

clean() { tr -cd 'A-Za-z0-9._ -' <<<"$1"; }
fqdn_ok() { [[ "$1" =~ ^[A-Za-z0-9.-]+$ ]] || { echo "API FQDN is invalid." >&2; exit 2; }; }

cmd="${1:-}"
case "$cmd" in
  auth-read)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    IFS= read -r token || true
    [ -n "$token" ] || { echo "auth-read needs the access token on stdin." >&2; exit 2; }
    out="$(mktemp)"; trap 'rm -f "$out"' EXIT
    code="$(printf 'Authorization: Bearer %s\n' "$token" | "$CURL" -sS --max-time 20 -o "$out" -w '%{http_code}' -H @- \
             "https://${fqdn}/api/products?page=1&pageSize=1" 2>/dev/null || true)"
    [ "$code" = "200" ] || err "Logged-in read GET /api/products returned HTTP $(clean "$code"), want 200."
    jq -e '(.items // .Items) | type == "array"' "$out" >/dev/null 2>&1 || err "Logged-in read GET /api/products did not return a paginated Items array."
    echo "Logged-in read passed (GET /api/products)" ;;
  anon-api)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    code="$("$CURL" -sS --max-time 15 -o /dev/null -w '%{http_code}' -X GET "https://${fqdn}/api/products?page=1&pageSize=1" 2>/dev/null || true)"
    case "$code" in
      401) echo "Unauthenticated API read rejected (GET /api/products -> 401): controllers and auth are live" ;;
      200) err "Unauthenticated GET /api/products returned 200: either auth is off or the request hit the SPA fallback, not the API." ;;
      *) err "Unauthenticated GET /api/products: HTTP $(clean "$code"), want 401." ;;
    esac ;;
  ready-mp)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    out="$(mktemp)"; trap 'rm -f "$out"' EXIT
    code="$("$CURL" -sS --max-time 20 -o "$out" -w '%{http_code}' "https://${fqdn}/health/ready" 2>/dev/null || true)"
    [ "$code" = "200" ] || err "GET /health/ready returned HTTP $(clean "$code"), want 200."

    jq -e '.entries.mercado_pago.status != null' "$out" >/dev/null 2>&1 \
      || err "GET /health/ready JSON is missing entries.mercado_pago (payment readiness check not registered)."
    mp_status="$(jq -r '.entries.mercado_pago.status // empty' "$out")"
    case "$mp_status" in
      Healthy)
        echo "Payment readiness passed (GET /health/ready includes mercado_pago=Healthy)" ;;
      Degraded)
        echo "GET /health/ready mercado_pago is Degraded (tenant MercadoPago config). Deploy smoke continues." >&2
        echo "Payment readiness warning (GET /health/ready mercado_pago=Degraded; treated as warning, not a deploy failure)" ;;
      Unhealthy)
        err "GET /health/ready mercado_pago status is 'Unhealthy'." ;;
      *)
        err "GET /health/ready mercado_pago status is '$(clean "$mp_status")', want Healthy (or Degraded warning)." ;;
    esac ;;
  oauth-callback)
    fqdn="${2:-}"; fqdn_ok "$fqdn"

    hdr="$(mktemp)"; trap 'rm -f "$hdr"' EXIT
    code="$("$CURL" -sS --max-time 15 -o /dev/null -D "$hdr" -w '%{http_code}' \
             "https://${fqdn}/api/stores/settings/mercadopago/oauth/callback" 2>/dev/null || true)"
    [ "$code" = "302" ] || err "OAuth callback without code/state returned HTTP $(clean "$code"), want 302."
    loc="$(tr -d '\r' <"$hdr" | awk 'tolower($1)=="location:"{sub(/^[^:]+:[ \t]*/,""); print; exit}')"
    echo "$loc" | grep -qE '/inventory/store-settings' \
      || err "OAuth callback Location does not point at /inventory/store-settings."
    echo "$loc" | grep -qE '[?&]oauth=error([&#]|$)' \
      || err "OAuth callback Location is missing oauth=error (got a non-error redirect without a code)."
    echo "OAuth callback route live (GET .../oauth/callback -> 302 store-settings?oauth=error)" ;;
  webhook-reject)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    cliente="${SMOKE_WEBHOOK_CLIENTE:-}"
    url="https://${fqdn}/api/webhooks/mercadopago"
    if [ -n "$cliente" ]; then
      [[ "$cliente" =~ ^[A-Fa-f0-9-]{36}$ ]] || { echo "SMOKE_WEBHOOK_CLIENTE must be a GUID." >&2; exit 2; }
      url="${url}?data.id=smoke-unsigned&cliente=${cliente}"
    fi

    code="$("$CURL" -sS --max-time 15 -o /dev/null -w '%{http_code}' -X POST \
             -H 'Content-Type: application/json' \
             -d '{"type":"payment","action":"payment.updated","data":{"id":"smoke-unsigned"}}' \
             "$url" 2>/dev/null || true)"
    case "$code" in
      403)
        echo "Unsigned webhook rejected (POST /api/webhooks/mercadopago -> 403)" ;;
      503)
        if [ -n "$cliente" ]; then
          err "Unsigned webhook with SMOKE_WEBHOOK_CLIENTE returned 503 (store unresolved or no webhook secret); want 403."
        fi
        echo "Unsigned webhook rejected (POST /api/webhooks/mercadopago -> 503; store unresolved or no credentials)" ;;
      2??) err "Unsigned webhook returned HTTP $(clean "$code"): unsigned requests must be rejected." ;;
      *) err "Unsigned webhook: HTTP $(clean "$code"), want 403 or 503." ;;
    esac ;;
  hsts)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    path="${3:-/health}"
    [[ "$path" =~ ^/[A-Za-z0-9._/-]*$ ]] || { echo "hsts path is invalid." >&2; exit 2; }
    hdr="$(mktemp)"; trap 'rm -f "$hdr"' EXIT
    code="$("$CURL" -sS --max-time 15 -o /dev/null -D "$hdr" -w '%{http_code}'              "https://${fqdn}${path}" 2>/dev/null || true)"

    [ "$code" != "000" ] && [ -n "$code" ] || err "HSTS probe https://${fqdn}${path} got no HTTP answer."
    sts="$(tr -d '\r' <"$hdr" | awk 'tolower($1)=="strict-transport-security:"{sub(/^[^:]+:[ \t]*/,""); print; exit}')"
    [ -n "$sts" ] || err "HTTPS https://${fqdn}${path} is missing Strict-Transport-Security (HTTP $(clean "$code"))."

    age="$(printf '%s' "$sts" | sed -n 's/.*max-age=\([0-9][0-9]*\).*/\1/p' | head -1)"
    [ -n "$age" ] || err "Strict-Transport-Security has no max-age (got '$(clean "$sts")')."
    [ "$age" -ge 31536000 ] || err "Strict-Transport-Security max-age=$(clean "$age") is below 31536000."
    echo "HSTS ok (https://${fqdn}${path} -> Strict-Transport-Security max-age=${age})"

    site="${SMOKE_SITE_FQDN:-}"
    if [ -n "$site" ]; then
      fqdn_ok "$site"
      shdr="$(mktemp)"; trap 'rm -f "$hdr" "$shdr"' EXIT
      scode="$("$CURL" -sS --max-time 15 -o /dev/null -D "$shdr" -w '%{http_code}'                "https://${site}/" 2>/dev/null || true)"
      [ "$scode" != "000" ] && [ -n "$scode" ] || err "HSTS site probe https://${site}/ got no HTTP answer."
      ssts="$(tr -d '\r' <"$shdr" | awk 'tolower($1)=="strict-transport-security:"{sub(/^[^:]+:[ \t]*/,""); print; exit}')"
      [ -n "$ssts" ] || err "Site https://${site}/ is missing Strict-Transport-Security (the web image must send it)."
      sage="$(printf '%s' "$ssts" | sed -n 's/.*max-age=\([0-9][0-9]*\).*/\1/p' | head -1)"

      [ -n "$sage" ] && [ "$sage" -ge 10886400 ] || err "Site Strict-Transport-Security max-age=$(clean "${sage:-missing}") is below 10886400."
      echo "HSTS site ok (https://${site}/ -> max-age=${sage})"
    fi ;;
*) echo "usage: $0 auth-read <fqdn>|anon-api <fqdn>|ready-mp <fqdn>|oauth-callback <fqdn>|webhook-reject <fqdn>|hsts <fqdn> [path]" >&2; exit 2 ;;
esac
