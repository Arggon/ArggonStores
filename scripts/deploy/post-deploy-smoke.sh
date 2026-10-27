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
#
# On any failed check the message points to the rollback in
# ArggonManager/docs/runbooks/prod-deploy-strategy.md §8 (the new version is already live by then).
# Inputs: AZURE_RESOURCE_GROUP (required for db-scripts/revision). DB_SCRIPTS_TIMEOUT (seconds,
# default 900), SMOKE_POLL_SECONDS (default 10). Test seams (scripts/tests/post-deploy-smoke.test.sh):
# AZ (default az), CURL (default curl), SLEEP (default sleep).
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
  *) echo "usage: $0 db-scripts <execution>|revision|auth-read <fqdn>|anon-api <fqdn>" >&2; exit 2 ;;
esac
