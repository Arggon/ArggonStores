#!/usr/bin/env bash
# Post-deploy smoke checks for the prod deploy (prod deploy strategy runbook, smoke gaps).
# Called by deploy-prod.sh after `aspire deploy`; each check is read-only or side-effect free.
#
#   post-deploy-smoke.sh db-scripts <execution-name>  wait for the db-scripts ACA job execution
#                                                    and fail unless it ends Succeeded
#   post-deploy-smoke.sh revision                    the api's latest revision is the ready one,
#                                                    active, Healthy, Provisioned, and running
#   post-deploy-smoke.sh auth-read <api-fqdn>        logged-in read: GET /api/products (page 1, size 1)
#                                                    with the token on stdin; expects 200 + an Items array
#   post-deploy-smoke.sh anon-api <api-fqdn>         unauthenticated GET /api/products must return 401
#                                                    (ProductsController is [Authorize]; pinned by
#                                                    ProductsControllerTests.GetProducts_WithoutAuth_Returns401).
#                                                    Proves requests reach the API controllers and auth is on.
#                                                    (A GET on the webhook route can't be used: the SPA
#                                                    fallback, MapFallbackToFile, answers unmatched GETs with 200.)
#   post-deploy-smoke.sh ready-mp <api-fqdn>         GET /health/ready is 200 and the JSON includes
#                                                    entries.mercado_pago (no live card charge). Healthy
#                                                    passes; Degraded is a warning (tenant config, exit 0);
#                                                    fail only on non-200, a missing entry, or Unhealthy.
#                                                    Does not prove a real payment would succeed.
#   post-deploy-smoke.sh oauth-callback <api-fqdn>   GET /api/stores/settings/mercadopago/oauth/callback
#                                                    without code/state must 302 to the store-settings
#                                                    page with oauth=error (callback route is live;
#                                                    no token exchange, no side effect).
#   post-deploy-smoke.sh webhook-reject <api-fqdn>   POST /api/webhooks/mercadopago without a valid
#                                                    signature must not be 2xx. 403 = store resolved and
#                                                    signature rejected; 503 = store unresolved / no
#                                                    credentials (also rejects the payload). Optional
#                                                    SMOKE_WEBHOOK_CLIENTE=<store-guid> pins a store so
#                                                    a missing signature should yield 403.
#   post-deploy-smoke.sh fallback-off                PosSettings__MercadoPago__FallbackEnabled on the
#                                                    api container app is false / absent (read-only az).
#                                                    Fail closed: az non-zero fails; secretRef fails (value
#                                                    not verifiable from plain env — do not treat as absent).
#   post-deploy-smoke.sh hsts <api-fqdn> [path]      HTTPS response includes Strict-Transport-Security
#                                                    with max-age >= 31536000 (default path /health).
#                                                    Optional SMOKE_SWA_FQDN=<swa-host> also checks the
#                                                    Static Web App (Azure SWA edge already sends HSTS;
#                                                    a missing header fails the optional check).
#
# On any failed check the message points to the rollback in
# ArggonManager/docs/runbooks/prod-deploy-strategy.md §8 (the new version is already live by then),
# except with SMOKE_REVISION_AT_ZERO=1 (labeled rollout, new revision still at 0%).
# Inputs: AZURE_RESOURCE_GROUP (required for db-scripts/revision/fallback-off). DB_SCRIPTS_TIMEOUT
# (seconds, default 900), SMOKE_POLL_SECONDS (default 10). Test seams
# (scripts/tests/post-deploy-smoke.test.sh): AZ (default az), CURL (default curl), SLEEP (default sleep).
# The access token is read from stdin and passed to curl through a header file on stdin (-H @-),
# never argv. Response bodies are never printed (they may hold tenant data).
# Exit codes: 0 ok, 1 check failed, 2 usage/invalid input.
set -euo pipefail
set +x
AZ="${AZ:-az}"; CURL="${CURL:-curl}"; SLEEP="${SLEEP:-sleep}"
DB_SCRIPTS_TIMEOUT="${DB_SCRIPTS_TIMEOUT:-900}"
SMOKE_POLL_SECONDS="${SMOKE_POLL_SECONDS:-10}"
REVISION_RETRIES="${REVISION_RETRIES:-6}"
for v in DB_SCRIPTS_TIMEOUT SMOKE_POLL_SECONDS REVISION_RETRIES; do
  [[ "${!v}" =~ ^[0-9]+$ ]] || { echo "##vso[task.logissue type=error]$v is invalid: use whole seconds." >&2; exit 2; }
done
ROLLBACK_HINT="The new version is already live: decide on rollback per ArggonManager/docs/runbooks/prod-deploy-strategy.md section 8 (Rollback)."
# Zero-percent rollout (deploy-prod.sh, API_REVISION_ROLLOUT=labeled): before the traffic shift the
# new revision is only on its label URL, so nothing is live yet.
if [ "${SMOKE_REVISION_AT_ZERO:-}" = 1 ]; then
  ROLLBACK_HINT="The new api revision is at 0% (label rel): the previous revision keeps 100% of traffic, nothing to roll back."
fi
err() { echo "##vso[task.logissue type=error]$* $ROLLBACK_HINT" >&2; exit 1; }
# Values from Azure or the API are reduced to a safe charset before they reach the log.
clean() { tr -cd 'A-Za-z0-9._ -' <<<"$1"; }
fqdn_ok() { [[ "$1" =~ ^[A-Za-z0-9.-]+$ ]] || { echo "##vso[task.logissue type=error]API FQDN is invalid." >&2; exit 2; }; }

cmd="${1:-}"
case "$cmd" in
  db-scripts)
    : "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
    exe="${2:-}"
    [[ "$exe" =~ ^[A-Za-z0-9-]+$ ]] || { echo "##vso[task.logissue type=error]db-scripts execution name is missing or invalid." >&2; exit 2; }
    waited=0
    while :; do
      status="$(clean "$("$AZ" containerapp job execution show -n db-scripts -g "$AZURE_RESOURCE_GROUP" --job-execution-name "$exe" --query properties.status -o tsv 2>/dev/null || true)")"
      case "$status" in
        Succeeded) echo "db-scripts execution $exe: Succeeded"; exit 0 ;;
        Failed|Stopped|Degraded) err "db-scripts execution $exe ended $status. Check its logs (az containerapp job logs show -n db-scripts --execution $exe) before trusting this deploy." ;;
      esac
      if [ "$waited" -ge "$DB_SCRIPTS_TIMEOUT" ]; then
        err "db-scripts execution $exe still '${status:-unknown}' after ${DB_SCRIPTS_TIMEOUT}s (DB_SCRIPTS_TIMEOUT)."
      fi
      echo "db-scripts execution $exe: ${status:-unknown} (waited ${waited}s)"
      "$SLEEP" "$SMOKE_POLL_SECONDS"; waited=$((waited + SMOKE_POLL_SECONDS))
      [ "$SMOKE_POLL_SECONDS" -gt 0 ] || waited=$((waited + 1))
    done ;;
  revision)
    : "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
    # Short retry: right after `aspire deploy` the revision can still be Activating/Provisioning.
    attempt=1
    while :; do
      problem=""
      names="$("$AZ" containerapp show -g "$AZURE_RESOURCE_GROUP" -n api --query "[properties.latestRevisionName, properties.latestReadyRevisionName]" -o tsv 2>/dev/null || true)"
      latest="$(clean "$(sed -n 1p <<<"$names")")"; ready="$(clean "$(sed -n 2p <<<"$names")")"
      if [ -z "$latest" ]; then problem="Could not read the api's latest revision."
      elif [ "$latest" != "$ready" ]; then problem="New api revision $latest is not the latest ready revision (ready: ${ready:-none}); traffic may still be on the old one."
      else
        info="$("$AZ" containerapp revision show -g "$AZURE_RESOURCE_GROUP" -n api --revision "$latest" \
          --query "[properties.active, properties.healthState, properties.provisioningState, properties.runningState]" -o tsv 2>/dev/null || true)"
        active="$(clean "$(sed -n 1p <<<"$info")")"; health="$(clean "$(sed -n 2p <<<"$info")")"
        prov="$(clean "$(sed -n 3p <<<"$info")")"; running="$(clean "$(sed -n 4p <<<"$info")")"
        echo "api revision $latest: active=$active health=$health provisioning=$prov running=$running (attempt $attempt)"
        if [ "$active" != "true" ]; then problem="api revision $latest is not active."
        elif [ "$health" != "Healthy" ]; then problem="api revision $latest health is '$health', not Healthy."
        elif [ "$prov" != "Provisioned" ]; then problem="api revision $latest provisioning is '$prov', not Provisioned."
        else case "$running" in Running|RunningAtMaxScale) ;; *) problem="api revision $latest running state is '$running'." ;; esac
        fi
      fi
      [ -n "$problem" ] || break
      [ "$attempt" -lt "$REVISION_RETRIES" ] || err "$problem (after $attempt attempts)"
      echo "revision not ready yet: $problem Retrying in ${SMOKE_POLL_SECONDS}s."
      "$SLEEP" "$SMOKE_POLL_SECONDS"; attempt=$((attempt + 1))
    done
    echo "api revision check passed" ;;
  auth-read)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    IFS= read -r token || true
    [ -n "$token" ] || { echo "##vso[task.logissue type=error]auth-read needs the access token on stdin." >&2; exit 2; }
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
    # Body is never printed. Require the mercado_pago entry (registered in Program.cs).
    jq -e '.entries.mercado_pago.status != null' "$out" >/dev/null 2>&1 \
      || err "GET /health/ready JSON is missing entries.mercado_pago (payment readiness check not registered)."
    mp_status="$(jq -r '.entries.mercado_pago.status // empty' "$out")"
    case "$mp_status" in
      Healthy)
        echo "Payment readiness passed (GET /health/ready includes mercado_pago=Healthy)" ;;
      Degraded)
        # Tenant config (store missing/placeholder/undecryptable token), not a deploy fault.
        echo "##vso[task.logissue type=warning]GET /health/ready mercado_pago is Degraded (tenant MercadoPago config). Deploy smoke continues." >&2
        echo "Payment readiness warning (GET /health/ready mercado_pago=Degraded; treated as warning, not a deploy failure)" ;;
      Unhealthy)
        err "GET /health/ready mercado_pago status is 'Unhealthy'." ;;
      *)
        err "GET /health/ready mercado_pago status is '$(clean "$mp_status")', want Healthy (or Degraded warning)." ;;
    esac ;;
  oauth-callback)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    # Follow no redirects: we want the 302 from the API callback itself.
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
      [[ "$cliente" =~ ^[A-Fa-f0-9-]{36}$ ]] || { echo "##vso[task.logissue type=error]SMOKE_WEBHOOK_CLIENTE must be a GUID." >&2; exit 2; }
      url="${url}?data.id=smoke-unsigned&cliente=${cliente}"
    fi
    # No x-signature header. Body is a minimal JSON payment notification shape.
    code="$("$CURL" -sS --max-time 15 -o /dev/null -w '%{http_code}' -X POST \
             -H 'Content-Type: application/json' \
             -d '{"type":"payment","action":"payment.updated","data":{"id":"smoke-unsigned"}}' \
             "$url" 2>/dev/null || true)"
    case "$code" in
      403)
        echo "Unsigned webhook rejected (POST /api/webhooks/mercadopago -> 403)" ;;
      503)
        # Store unresolved or no webhook secret: still not accepted. When SMOKE_WEBHOOK_CLIENTE
        # is set we expect 403 (signature check); 503 then means the store has no credentials.
        if [ -n "$cliente" ]; then
          err "Unsigned webhook with SMOKE_WEBHOOK_CLIENTE returned 503 (store unresolved or no webhook secret); want 403."
        fi
        echo "Unsigned webhook rejected (POST /api/webhooks/mercadopago -> 503; store unresolved or no credentials)" ;;
      2??) err "Unsigned webhook returned HTTP $(clean "$code"): unsigned requests must be rejected." ;;
      *) err "Unsigned webhook: HTTP $(clean "$code"), want 403 or 503." ;;
    esac ;;
  fallback-off)
    : "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
    # Read only the FallbackEnabled env name. Never print other env values (may hold secrets).
    # Fail closed: az failure must not look like "absent"; secretRef must not look like "absent".
    raw=""; secret_ref=""
    if ! raw="$("$AZ" containerapp show -g "$AZURE_RESOURCE_GROUP" -n api \
            --query "properties.template.containers[0].env[?name=='PosSettings__MercadoPago__FallbackEnabled'].value | [0]" \
            -o tsv 2>/dev/null)"; then
      err "az containerapp show failed reading PosSettings__MercadoPago__FallbackEnabled.value (auth/RG/app?). Cannot confirm fallback is off."
    fi
    if ! secret_ref="$("$AZ" containerapp show -g "$AZURE_RESOURCE_GROUP" -n api \
            --query "properties.template.containers[0].env[?name=='PosSettings__MercadoPago__FallbackEnabled'].secretRef | [0]" \
            -o tsv 2>/dev/null)"; then
      err "az containerapp show failed reading PosSettings__MercadoPago__FallbackEnabled.secretRef (auth/RG/app?). Cannot confirm fallback is off."
    fi
    val="$(clean "${raw:-}")"
    sref="$(clean "${secret_ref:-}")"
    if [ -n "$sref" ]; then
      err "PosSettings__MercadoPago__FallbackEnabled is set via secretRef (name '$sref'); value cannot be verified from the plain env. Map it as a literal false in the AppHost / variable group, not a secretRef."
    fi
    case "$val" in
      ""|false|False|FALSE|0)
        echo "MercadoPago global fallback is off (PosSettings__MercadoPago__FallbackEnabled=${val:-absent})" ;;
      *)
        err "PosSettings__MercadoPago__FallbackEnabled is '$val' (want false/absent). Per-store credentials would fall back to the platform token." ;;
    esac ;;
    hsts)
    fqdn="${2:-}"; fqdn_ok "$fqdn"
    path="${3:-/health}"
    [[ "$path" =~ ^/[A-Za-z0-9._/-]*$ ]] || { echo "##vso[task.logissue type=error]hsts path is invalid." >&2; exit 2; }
    hdr="$(mktemp)"; trap 'rm -f "$hdr"' EXIT
    code="$("$CURL" -sS --max-time 15 -o /dev/null -D "$hdr" -w '%{http_code}'              "https://${fqdn}${path}" 2>/dev/null || true)"
    # Any answer is fine for the header check (health 200, products 401); connection failure is not.
    [ "$code" != "000" ] && [ -n "$code" ] || err "HSTS probe https://${fqdn}${path} got no HTTP answer."
    sts="$(tr -d '\r' <"$hdr" | awk 'tolower($1)=="strict-transport-security:"{sub(/^[^:]+:[ \t]*/,""); print; exit}')"
    [ -n "$sts" ] || err "HTTPS https://${fqdn}${path} is missing Strict-Transport-Security (HTTP $(clean "$code"))."
    # Require max-age >= 31536000 (365d). includeSubDomains optional but preferred.
    age="$(printf '%s' "$sts" | sed -n 's/.*max-age=\([0-9][0-9]*\).*/\1/p' | head -1)"
    [ -n "$age" ] || err "Strict-Transport-Security has no max-age (got '$(clean "$sts")')."
    [ "$age" -ge 31536000 ] || err "Strict-Transport-Security max-age=$(clean "$age") is below 31536000."
    echo "HSTS ok (https://${fqdn}${path} -> Strict-Transport-Security max-age=${age})"
    # Optional SWA edge assert (Azure SWA injects HSTS; not declared in staticwebapp.config.json).
    swa="${SMOKE_SWA_FQDN:-}"
    if [ -n "$swa" ]; then
      fqdn_ok "$swa"
      shdr="$(mktemp)"; trap 'rm -f "$hdr" "$shdr"' EXIT
      scode="$("$CURL" -sS --max-time 15 -o /dev/null -D "$shdr" -w '%{http_code}'                "https://${swa}/" 2>/dev/null || true)"
      [ "$scode" != "000" ] && [ -n "$scode" ] || err "HSTS SWA probe https://${swa}/ got no HTTP answer."
      ssts="$(tr -d '\r' <"$shdr" | awk 'tolower($1)=="strict-transport-security:"{sub(/^[^:]+:[ \t]*/,""); print; exit}')"
      [ -n "$ssts" ] || err "SWA https://${swa}/ is missing Strict-Transport-Security (edge should send it)."
      sage="$(printf '%s' "$ssts" | sed -n 's/.*max-age=\([0-9][0-9]*\).*/\1/p' | head -1)"
      # SWA platform currently sends 10886400 (126d) with preload; accept >= 10886400 for the edge check.
      [ -n "$sage" ] && [ "$sage" -ge 10886400 ] || err "SWA Strict-Transport-Security max-age=$(clean "${sage:-missing}") is below 10886400."
      echo "HSTS SWA ok (https://${swa}/ -> max-age=${sage})"
    fi ;;
*) echo "usage: $0 db-scripts <execution>|revision|auth-read <fqdn>|anon-api <fqdn>|ready-mp <fqdn>|oauth-callback <fqdn>|webhook-reject <fqdn>|fallback-off|hsts <fqdn> [path]" >&2; exit 2 ;;
esac
