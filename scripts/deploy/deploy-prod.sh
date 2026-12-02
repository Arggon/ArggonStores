#!/usr/bin/env bash






set -euo pipefail
: "${AZURE_RESOURCE_GROUP:?}" "${AZURE_SUBSCRIPTION_ID:?}" "${AZURE_LOCATION:?}"
: "${API_IMAGE_TAG:?API_IMAGE_TAG must be set: the tag of the pre-built ghcr.io/arggon/arggonstores-api and arggonstores-db-scripts images (never latest)}"
DRY_RUN="${DRY_RUN:-0}"
case "$API_IMAGE_TAG" in
  latest | "" | *[!A-Za-z0-9_.-]* | [!A-Za-z0-9_]*)
    echo "##vso[task.logissue type=error]API_IMAGE_TAG must be an immutable image tag such as sha-<commit> or 1.2.3, got: ${API_IMAGE_TAG}" >&2; exit 1 ;;
esac
[ "${#API_IMAGE_TAG}" -le 128 ] || { echo "##vso[task.logissue type=error]API_IMAGE_TAG is longer than 128 characters" >&2; exit 1; }
: "${DATAPROTECTION_BLOB_URI:?DATAPROTECTION_BLOB_URI must be set: the https://<account>.blob.core.windows.net/<container> where the API persists its Data Protection key ring}"
if ! [[ "$DATAPROTECTION_BLOB_URI" =~ ^https://[a-z0-9]{3,24}\.blob\.core\.windows\.net/[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$ ]]; then
  echo "##vso[task.logissue type=error]DATAPROTECTION_BLOB_URI must be the container URL https://<account>.blob.core.windows.net/<container>, without a blob path or a SAS token" >&2; exit 1
fi
API_DB_IDENTITY="${API_DB_IDENTITY:-api_db_identity-zte5gyclyjcfe}"
RG="$AZURE_RESOURCE_GROUP"




. "$(dirname "${BASH_SOURCE[0]}")/lib/optional-env.sh"





for tool in az dotnet jq curl npm; do
  command -v "$tool" >/dev/null || { echo "Required tool '$tool' not found on this agent" >&2; exit 1; }
done
if ! command -v aspire >/dev/null; then
  : "${ASPIRE_CLI_VERSION:?ASPIRE_CLI_VERSION must be set (azure-pipelines.yml deploy stage)}"
  echo "== Install Aspire CLI $ASPIRE_CLI_VERSION with its DCP bundle (not on PATH)"
  curl -sSL https://aspire.dev/install.sh | bash -s -- --version "$ASPIRE_CLI_VERSION" --skip-path -i "$HOME/.aspire/bin"
  export PATH="$HOME/.aspire/bin:$PATH"
  version="$(aspire --version)"
  case "$version" in "$ASPIRE_CLI_VERSION"*) ;; *) echo "Expected Aspire CLI $ASPIRE_CLI_VERSION" >&2; exit 1 ;; esac
  grep -q '"source":"script"' "$HOME/.aspire/bin/.aspire-install.json"
fi

echo "== Confirm Azure identity"
az account show --query "{subscription:id, user:user.name}" -o json

echo "== Resolve SWA origin"
host="$(az staticwebapp show -n arggonstores-pos -g "$RG" --query defaultHostname -o tsv)"
[ -n "$host" ] || { echo "SWA origin not found" >&2; exit 1; }


SWA_ORIGIN="https://${host}"
echo "SWA_ORIGIN=$SWA_ORIGIN"







DEPLOY_IS_PROD=1
DEPLOY_ENV_VALUE="${DEPLOY_ENV:-}"
if [ -n "${TF_BUILD:-}" ]; then
  deploy_mode_why="TF_BUILD is set (Azure Pipelines run)"
elif [ "$(printf '%s' "$RG" | tr '[:upper:]' '[:lower:]')" = "arggonstoresprod" ]; then
  deploy_mode_why="resource group is the prod RG (ArggonStoresProd)"
else
  case "$DEPLOY_ENV_VALUE" in


    dev) DEPLOY_IS_PROD=0; deploy_mode_why="explicit DEPLOY_ENV=dev, no TF_BUILD, non-prod RG" ;;
    local) DEPLOY_IS_PROD=0; deploy_mode_why="explicit DEPLOY_ENV=local, no TF_BUILD, non-prod RG" ;;
    "") deploy_mode_why="DEPLOY_ENV=unset (only DEPLOY_ENV=dev|local selects warnings)" ;;
    *) deploy_mode_why="DEPLOY_ENV=other (not exactly dev or local; value not printed)" ;;
  esac
fi
echo "Deploy strictness: $([ "$DEPLOY_IS_PROD" = 1 ] && echo "prod (fail closed)" || echo "dev/local (warnings)"): $deploy_mode_why"
MP_CALLBACK_PATH="/api/stores/settings/mercadopago/oauth/callback"









POS_ORIGIN="$SWA_ORIGIN"
CORS_ADDITIONAL_ORIGINS=""
case "${PUBLIC_ORIGIN:-}" in
  ""|'$(PUBLIC_ORIGIN)')
    echo "PUBLIC_ORIGIN not set: public origin is the SWA default origin" ;;
  *)
    public_origin="$(printf '%s' "${PUBLIC_ORIGIN%/}" | tr '[:upper:]' '[:lower:]')"
    if ! [[ "$public_origin" =~ ^https://[a-z0-9]([a-z0-9.-]*[a-z0-9])?(:[0-9]{1,5})?$ ]]; then
      echo "##vso[task.logissue type=error]PUBLIC_ORIGIN must be an https origin with no path, query or trailing slash (e.g. https://arggonstores.com), got: ${PUBLIC_ORIGIN}" >&2
      exit 1
    fi
    if [ "$public_origin" != "$SWA_ORIGIN" ]; then
      POS_ORIGIN="$public_origin"
      CORS_ADDITIONAL_ORIGINS="$SWA_ORIGIN"
    fi ;;
esac
echo "POS_ORIGIN=$POS_ORIGIN"
[ -z "$CORS_ADDITIONAL_ORIGINS" ] || echo "Additional CORS origins: $CORS_ADDITIONAL_ORIGINS"








if [ "$POS_ORIGIN" = "$SWA_ORIGIN" ]; then
  echo "== Guard: SWA custom domains vs PUBLIC_ORIGIN"
  swa_default_host="$(printf '%s' "${SWA_ORIGIN#https://}" | tr '[:upper:]' '[:lower:]')"
  if swa_bound="$(az staticwebapp hostname list -n arggonstores-pos -g "$RG" --query "[].name" -o tsv 2>/dev/null)"; then
    swa_custom=""
    for h in $(printf '%s' "$swa_bound" | tr '[:upper:]' '[:lower:]'); do


      case "$h" in
        "$swa_default_host") ;;
        ''|*[!a-z0-9.-]*|.*|*.) echo "##vso[task.logissue type=warning]The SWA custom-domain list returned an entry that is not a host name; it was not checked (value not printed)." ;;
        *) swa_custom="$swa_custom $h" ;;
      esac
    done
    swa_custom="${swa_custom# }"
    if [ -n "$swa_custom" ]; then
      echo "##vso[task.logissue type=warning]SWA custom domain(s) bound ($swa_custom) while PUBLIC_ORIGIN is unset: a custom domain is serving the SPA but PUBLIC_ORIGIN is unset, so CORS rejects it (Cors:AllowedOrigins only has $SWA_ORIGIN). Set PUBLIC_ORIGIN=https://<custom-host> and redeploy, or unbind the domain."
    else
      echo "SWA custom domains: none bound besides the default host $swa_default_host"
    fi
  else
    echo "##vso[task.logissue type=warning]Could not list custom domains on Static Web App arggonstores-pos while PUBLIC_ORIGIN is unset; the bound-custom-domain guard did not run (deploy continues)."
  fi
fi










API_CUSTOM_DOMAIN_VALUE=""; API_CUSTOM_DOMAIN_CERT_VALUE=""
case "${API_CUSTOM_DOMAIN:-}" in ""|'$(API_CUSTOM_DOMAIN)') ;; *) API_CUSTOM_DOMAIN_VALUE="$(printf '%s' "$API_CUSTOM_DOMAIN" | tr '[:upper:]' '[:lower:]')" ;; esac
case "${API_CUSTOM_DOMAIN_CERTIFICATE:-}" in ""|'$(API_CUSTOM_DOMAIN_CERTIFICATE)') ;; *) API_CUSTOM_DOMAIN_CERT_VALUE="$API_CUSTOM_DOMAIN_CERTIFICATE" ;; esac
if [ -n "$API_CUSTOM_DOMAIN_VALUE" ] || [ -n "$API_CUSTOM_DOMAIN_CERT_VALUE" ]; then
  if [ -z "$API_CUSTOM_DOMAIN_VALUE" ] || [ -z "$API_CUSTOM_DOMAIN_CERT_VALUE" ]; then
    echo "##vso[task.logissue type=error]API_CUSTOM_DOMAIN and API_CUSTOM_DOMAIN_CERTIFICATE must be set together (bind the managed certificate in the portal first)" >&2
    exit 1
  fi
  if ! [[ "$API_CUSTOM_DOMAIN_VALUE" =~ ^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$ ]]; then
    echo "##vso[task.logissue type=error]API_CUSTOM_DOMAIN must be a bare host name (e.g. api.arggonstores.com), got: ${API_CUSTOM_DOMAIN}" >&2
    exit 1
  fi
  if ! [[ "$API_CUSTOM_DOMAIN_CERT_VALUE" =~ ^[A-Za-z0-9][A-Za-z0-9._-]{0,259}$ ]]; then
    echo "##vso[task.logissue type=error]API_CUSTOM_DOMAIN_CERTIFICATE must be the managed certificate resource name, got: ${API_CUSTOM_DOMAIN_CERTIFICATE}" >&2
    exit 1
  fi
  API_PUBLIC_BASE="https://${API_CUSTOM_DOMAIN_VALUE}"
  echo "API custom domain: $API_CUSTOM_DOMAIN_VALUE (certificate $API_CUSTOM_DOMAIN_CERT_VALUE)"
else
  API_PUBLIC_BASE=""
  echo "API custom domain not set: the API keeps only its Container App FQDN"
fi



API_FQDN_PRE=""
api_fqdn_pre() {
  [ -n "$API_FQDN_PRE" ] || API_FQDN_PRE="$(az containerapp show -g "$RG" -n api --query properties.configuration.ingress.fqdn -o tsv 2>/dev/null | tr '[:upper:]' '[:lower:]' || true)"
}







API_PUBLIC_HOST_PARAM=""
case "${API_PUBLIC_HOST:-}" in
  ""|'$(API_PUBLIC_HOST)') ;;
  *)
    api_public_host="$(printf '%s' "$API_PUBLIC_HOST" | tr '[:upper:]' '[:lower:]')"
    if [ -n "$API_CUSTOM_DOMAIN_VALUE" ] && [ "$api_public_host" = "$API_CUSTOM_DOMAIN_VALUE" ]; then
      echo "API_PUBLIC_HOST = API_CUSTOM_DOMAIN: public API base is https://$API_CUSTOM_DOMAIN_VALUE"
    elif api_fqdn_pre && [ -n "$API_FQDN_PRE" ] && [ "$api_public_host" = "$API_FQDN_PRE" ]; then
      if [ -n "$API_CUSTOM_DOMAIN_VALUE" ]; then
        API_PUBLIC_BASE=""
        API_PUBLIC_HOST_PARAM="$api_public_host"
        echo "##vso[task.logissue type=warning]API_PUBLIC_HOST keep-binding mode: $API_CUSTOM_DOMAIN_VALUE stays bound, but the public API base goes back to https://$api_public_host (rollback step 1)."
      else
        echo "API_PUBLIC_HOST is the Container App FQDN (no custom domain): unchanged"
      fi
    else
      echo "##vso[task.logissue type=error]API_PUBLIC_HOST must be API_CUSTOM_DOMAIN or the Container App FQDN (${API_FQDN_PRE:-lookup failed}), got: ${API_PUBLIC_HOST}" >&2
      exit 1
    fi ;;
esac






















API_ROLLOUT=0; API_SHIFT=0; API_SECURITY=0; API_CUTOVER=0
case "${API_SECURITY_FIX:-}" in
  ""|False|false|'$(API_SECURITY_FIX)') ;;
  True|true) API_SECURITY=1 ;;
  *) echo "##vso[task.logissue type=error]API_SECURITY_FIX must be true or false (or unset)." >&2; exit 1 ;;
esac
case "${API_PREV_BAKE_MINUTES:-}" in
  ""|'$(API_PREV_BAKE_MINUTES)') API_BAKE_MIN=10 ;;
  *) [[ "$API_PREV_BAKE_MINUTES" =~ ^[0-9]{1,3}$ ]] && [ "$((10#$API_PREV_BAKE_MINUTES))" -le 120 ] \
       || { echo "##vso[task.logissue type=error]API_PREV_BAKE_MINUTES must be whole minutes from 0 to 120 (or unset = 10)." >&2; exit 1; }
     API_BAKE_MIN="$((10#$API_PREV_BAKE_MINUTES))" ;;
esac
case "${API_TRAFFIC_SHIFT:-}" in
  ""|False|false|'$(API_TRAFFIC_SHIFT)') ;;
  True|true) API_SHIFT=1 ;;
  *) echo "##vso[task.logissue type=error]API_TRAFFIC_SHIFT must be true or false (or unset)." >&2; exit 1 ;;
esac
case "${API_REVISION_ROLLOUT:-}" in
  ""|off|'$(API_REVISION_ROLLOUT)') echo "API revision rollout: direct (new revision gets 100% at deploy)" ;;
  labeled) API_ROLLOUT=1
    if [ "$API_SHIFT" = 1 ]; then echo "API revision rollout: labeled + shift (new revision at 0% behind label rel, smoke, then shift 100% to it)"
    else echo "API revision rollout: labeled, hold at 0% (new revision behind label rel, smoke; traffic stays on the previous revision)"; fi ;;
  cutover)
    [ "$API_SHIFT" = 0 ] || { echo "##vso[task.logissue type=error]apiTrafficShift is only for labeled; a cutover run always shifts (leave apiTrafficShift false)." >&2; exit 1; }
    API_ROLLOUT=1; API_SHIFT=1; API_CUTOVER=1
    echo "API revision rollout: cutover (no deploy: held revision of this commit, re-smoke on label rel, shift, public hosts, SPA)" ;;
  *) echo "##vso[task.logissue type=error]API_REVISION_ROLLOUT must be 'labeled', 'cutover' or 'off' (or unset)." >&2; exit 1 ;;
esac
if [ "$API_SHIFT" = 1 ] && [ "$API_ROLLOUT" = 0 ]; then
  echo "##vso[task.logissue type=error]API_TRAFFIC_SHIFT=true needs API_REVISION_ROLLOUT=labeled (apiTrafficShift only applies to a labeled rollout)." >&2; exit 1
fi






RUN_COMMIT=""
if [ "$DEPLOY_IS_PROD" = 1 ] || [ "$API_ROLLOUT" = 1 ]; then
  RUN_COMMIT="$(bash scripts/deploy/check-run-commit.sh)" || exit 1
fi
if [ "$API_ROLLOUT" = 1 ]; then
  echo "Previous revision after a shift: $([ "$API_SECURITY" = 1 ] && echo 'deactivated right after the public-host smokes (security fix)' || echo "deactivated after a ${API_BAKE_MIN}-minute bake window")"
fi







echo "== Guard: custom domains bound on Container App api"
hostlist_err="$(mktemp)"
if bound_hosts="$(az containerapp hostname list -g "$RG" -n api --query "[].name" -o tsv 2>"$hostlist_err")"; then
  dropped=""
  for h in $(printf '%s' "$bound_hosts" | tr '[:upper:]' '[:lower:]'); do
    [ "$h" = "$API_CUSTOM_DOMAIN_VALUE" ] || dropped="$dropped $h"
  done
  dropped="${dropped# }"
  if [ -z "$dropped" ]; then
    echo "Bound custom domains: ${bound_hosts:-none} (kept by this deploy)"
  elif [ "${API_CUSTOM_DOMAIN_REMOVE:-}" = "yes" ]; then
    echo "##vso[task.logissue type=warning]API_CUSTOM_DOMAIN_REMOVE=yes: this deploy removes custom domain(s) $dropped from Container App api"
  else
    echo "##vso[task.logissue type=error]Container App api has custom domain(s) bound that this deploy would REMOVE: $dropped. Set API_CUSTOM_DOMAIN and API_CUSTOM_DOMAIN_CERTIFICATE for it (keep the binding), or set API_CUSTOM_DOMAIN_REMOVE=yes to remove it deliberately (runbook Step 2 rollback)." >&2
    rm -f "$hostlist_err"; exit 1
  fi
else




  hostlist_msg="$(head -c 300 "$hostlist_err" | tr '\n' ' ')"
  if [ "$DEPLOY_IS_PROD" != 1 ]; then
    echo "##vso[task.logissue type=warning]Could not list custom domains on Container App api ($hostlist_msg); binding-loss guard skipped (dev/local run)."
  elif [ "${API_CUSTOM_DOMAIN_REMOVE:-}" = "yes" ]; then
    echo "##vso[task.logissue type=warning]BINDING GUARD BYPASSED by API_CUSTOM_DOMAIN_REMOVE=yes: could not list custom domains on Container App api ($hostlist_msg); this deploy may remove any bound custom domain."
  elif [ "${API_CUSTOM_DOMAIN_GUARD_OVERRIDE:-}" = "yes" ]; then
    echo "##vso[task.logissue type=warning]BREAK-GLASS: API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes: binding-loss guard skipped although the custom-domain lookup failed ($hostlist_msg). Remove the override right after this deploy."
  else
    echo "##vso[task.logissue type=error]Could not list custom domains on Container App api ($hostlist_msg), so the binding-loss guard can't run. Fix the az access/lookup and re-run; break-glass only: API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes (runbook Step 2)." >&2
    rm -f "$hostlist_err"; exit 1
  fi
fi
rm -f "$hostlist_err"






case "${MERCADOPAGO_REDIRECT_URI:-}" in
  ""|'$(MERCADOPAGO_REDIRECT_URI)') MERCADOPAGO_REDIRECT_URI="" ;;
esac




if [ -n "${MERCADOPAGO_REDIRECT_URI:-}" ]; then
  expected_cb=""
  if [ -n "$API_PUBLIC_BASE" ]; then
    expected_cb="${API_PUBLIC_BASE}${MP_CALLBACK_PATH}"
  elif [ -n "$API_PUBLIC_HOST_PARAM" ]; then
    expected_cb="https://${API_PUBLIC_HOST_PARAM}${MP_CALLBACK_PATH}"
  fi
  if [ -n "$expected_cb" ] && [ "$MERCADOPAGO_REDIRECT_URI" != "$expected_cb" ]; then
    cb_msg="MERCADOPAGO_REDIRECT_URI ($MERCADOPAGO_REDIRECT_URI) is not on the public API host; MercadoPago account linking would fail. Set it to $expected_cb (registered on the MercadoPago app) or clear it."
    if [ "$DEPLOY_IS_PROD" = 1 ]; then
      echo "##vso[task.logissue type=error]$cb_msg" >&2; exit 1
    fi
    echo "##vso[task.logissue type=warning]$cb_msg (dev/local run: warning only)"
  fi
fi







if [ "$POS_ORIGIN" != "$SWA_ORIGIN" ]; then


  scripts/deploy/set-canonical-origin.sh --check "$POS_ORIGIN" "${SWA_ORIGIN#https://}" || {
    echo "##vso[task.logissue type=error]PUBLIC_ORIGIN/SWA host don't match the hard-coded canonical-host.js redirect" >&2; exit 1; }
  echo "== Gate: public origin $POS_ORIGIN serves the SPA over valid HTTPS"
  gate_body="$(mktemp)"
  gate_code="$(curl -sS --max-time 20 -o "$gate_body" -w '%{http_code}' "$POS_ORIGIN/" 2>/dev/null || true)"
  if [ "$gate_code" != "200" ] || ! grep -q '<div id="app">' "$gate_body"; then
    rm -f "$gate_body"
    echo "##vso[task.logissue type=error]PUBLIC_ORIGIN $POS_ORIGIN is not serving the SPA over valid HTTPS (HTTP ${gate_code:-none}). Finish the SWA custom domain (Ready) and apex DNS first, or unset PUBLIC_ORIGIN." >&2
    exit 1
  fi
  rm -f "$gate_body"
  echo "Public origin gate passed"
fi



API_PREV_REVISION=""
if [ "$API_ROLLOUT" = 1 ]; then
  echo "== Rollout: current api revision (read-only)"
  API_PREV_REVISION="$(scripts/deploy/api-revision-rollout.sh current)"
  echo "Current api revision (kept at 100% until the label smokes pass): $API_PREV_REVISION"
fi
API_NEW_REVISION=""
if [ "$API_CUTOVER" = 1 ]; then

  echo "== Cutover: held revision and its commit (read-only)"
  API_NEW_REVISION="$(scripts/deploy/api-revision-rollout.sh held)"
  [ "$API_NEW_REVISION" != "$API_PREV_REVISION" ] || { echo "##vso[task.logissue type=error]The held revision $API_NEW_REVISION already has 100%: nothing to cut over." >&2; exit 1; }
  held_commit="$(scripts/deploy/api-revision-rollout.sh commit-of "$API_NEW_REVISION")"
  if [ "$held_commit" != "$RUN_COMMIT" ]; then
    echo "##vso[task.logissue type=error]Cutover refused, nothing changed: held revision $API_NEW_REVISION was deployed from $held_commit, but this run is $RUN_COMMIT. Queue the cutover on the held commit (or run a new hold)." >&2
    exit 1
  fi
  echo "Held revision $API_NEW_REVISION was deployed from this run's commit $RUN_COMMIT; previous $API_PREV_REVISION keeps 100% until the shift"
fi

dataprotection_store_check() {
  local account scope principal roles
  account="${DATAPROTECTION_BLOB_URI#https://}"; account="${account%%.*}"
  scope="$(az storage account show -g "$RG" -n "$account" --query id -o tsv)" \
    || { echo "##vso[task.logissue type=error]DATAPROTECTION_BLOB_URI names the storage account $account, which was not found in $RG; stopped." >&2; exit 1; }
  principal="$(az identity show -g "$RG" -n "$API_DB_IDENTITY" --query principalId -o tsv)" \
    || { echo "##vso[task.logissue type=error]The identity of the API ($API_DB_IDENTITY) was not found in $RG; stopped." >&2; exit 1; }
  roles="$(az role assignment list --assignee-object-id "$principal" --all \
    --query "[?starts_with('$scope', scope) && contains(['Storage Blob Data Contributor', 'Storage Blob Data Owner'], roleDefinitionName)].roleDefinitionName" -o tsv | sort -u | tr '\n' ' ')" \
    || { echo "##vso[task.logissue type=error]The role assignments of $API_DB_IDENTITY on $account could not be read; stopped." >&2; exit 1; }
  [ -n "${roles// /}" ] || { echo "##vso[task.logissue type=error]$API_DB_IDENTITY has neither Storage Blob Data Contributor nor Storage Blob Data Owner on $account: the new revision could not read the Data Protection key ring and no store could decrypt its MercadoPago credentials. stopped." >&2; exit 1; }
  echo "Data Protection key ring: $DATAPROTECTION_BLOB_URI ($API_DB_IDENTITY: ${roles% })"
}
dataprotection_store_check

if [ "$DRY_RUN" = "1" ]; then
  echo "== DRY RUN: checking resources only"

  [ "$API_CUTOVER" = 0 ] || echo "DRY RUN: a real cutover run would re-smoke $API_NEW_REVISION on label rel, shift it to 100% from $API_PREV_REVISION by name, check the public hosts, publish the SPA, then retire $API_PREV_REVISION"
  [ "$API_ROLLOUT" = 0 ] || [ "$API_CUTOVER" = 1 ] || echo "DRY RUN: a real run would add the new api revision at 0% (label rel) beside $API_PREV_REVISION; traffic unchanged; after the label smokes: $([ "$API_SHIFT" = 1 ] && echo 'shift 100% to it, then publish the SPA' || echo "hold at 0% ($API_PREV_REVISION keeps 100%, SPA not published)")"
  az containerapp show -g "$RG" -n api --query "{name:name,fqdn:properties.configuration.ingress.fqdn}" -o json
  az containerapp job show -g "$RG" -n db-scripts --query name -o tsv
  for v in JWT_SECRET MERCADOPAGO_CLIENT_ID MERCADOPAGO_CLIENT_SECRET MERCADOPAGO_PLATFORM_ACCESS_TOKEN MERCADOPAGO_WEBHOOK_SECRET ADMIN_USERNAME ADMIN_PASSWORD ADMIN_ROLE; do
    [ -n "${!v:-}" ] && echo "  $v: set" || { echo "  $v: MISSING" >&2; exit 1; }
  done

  scripts/deploy/apply-migrations.sh list
  echo "DRY RUN OK: nothing deployed"
  exit 0
fi





if [ "$API_CUTOVER" = 1 ]; then

  echo "== Apply EF migrations: skipped (cutover: applied by the hold run of this commit)"
  MIGRATIONS_APPLIED=yes
elif [ "${MIGRATIONS_APPLIED:-}" = "yes" ]; then
  echo "== Apply EF migrations: skipped, manual MIGRATIONS_APPLIED=yes ack (runtime parameter)"
else
  scripts/deploy/apply-migrations.sh apply
  MIGRATIONS_APPLIED=yes

  if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setvariable variable=MIGRATIONS_APPLIED;isOutput=true]yes"; fi
fi



if [ "${MIGRATIONS_APPLIED:-}" != "yes" ]; then
  echo "##vso[task.logissue type=error]MIGRATIONS_APPLIED is not 'yes'. Apply pending EF migrations first (docs/runbooks/migrate-before-deploy.md), then re-run with MIGRATIONS_APPLIED=yes." >&2
  exit 1
fi
echo "Migration pre-flight: MIGRATIONS_APPLIED=yes acknowledged"


scripts/deploy/apply-migrations.sh verify

case "${MIGRATE_ONLY:-false}" in
  true | True | TRUE)
    echo "== Migrate only: migrations applied and verified; stopping before aspire deploy"
    exit 0 ;;
esac

db_exec=""
if [ "$API_CUTOVER" = 0 ]; then



postgres_param=()
POSTGRES_EXISTING_SERVER_VALUE="${POSTGRES_EXISTING_SERVER:-}"
case "$POSTGRES_EXISTING_SERVER_VALUE" in
  ""|'$(POSTGRES_EXISTING_SERVER)') POSTGRES_EXISTING_SERVER_VALUE="" ;;
esac
if [ -n "$POSTGRES_EXISTING_SERVER_VALUE" ]; then
  if ! [[ "$POSTGRES_EXISTING_SERVER_VALUE" =~ ^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$ ]]; then
    echo "##vso[task.logissue type=error]POSTGRES_EXISTING_SERVER must be an Azure PostgreSQL Flexible Server name (lowercase letters, digits and '-')" >&2
    exit 1
  fi
  echo "PostgreSQL: referencing existing server $POSTGRES_EXISTING_SERVER_VALUE (ADR-0013)"
  postgres_param=("Parameters__postgres-existing-server=$POSTGRES_EXISTING_SERVER_VALUE")
fi

echo "== Deploy to Azure (aspire deploy)"
(
  cd aspire/ArggonStores.AppHost
  export Azure__SubscriptionId="$AZURE_SUBSCRIPTION_ID"
  export Azure__Location="$AZURE_LOCATION"
  export Azure__ResourceGroup="$RG"
  export Parameters__jwt_secret="$JWT_SECRET"


  export Parameters__mercadopago_client_id="$MERCADOPAGO_CLIENT_ID"
  export Parameters__mercadopago_client_secret="$MERCADOPAGO_CLIENT_SECRET"





  if [ -z "${MERCADOPAGO_REDIRECT_URI:-}" ] && [ -n "$API_PUBLIC_BASE" ]; then
    MERCADOPAGO_REDIRECT_URI="${API_PUBLIC_BASE}${MP_CALLBACK_PATH}"
  elif [ -z "${MERCADOPAGO_REDIRECT_URI:-}" ]; then
    api_fqdn_pre; api_fqdn="$API_FQDN_PRE"
    [ -n "$api_fqdn" ] || { echo "MERCADOPAGO_REDIRECT_URI unset and API FQDN not found" >&2; exit 1; }
    MERCADOPAGO_REDIRECT_URI="https://${api_fqdn}${MP_CALLBACK_PATH}"
  fi
  case "$MERCADOPAGO_REDIRECT_URI" in
    *"$MP_CALLBACK_PATH") ;;
    *) echo "##vso[task.logissue type=warning]MERCADOPAGO_REDIRECT_URI does not end with ${MP_CALLBACK_PATH}; MercadoPago account linking will fail." ;;
  esac
  echo "MercadoPago redirect URI: $MERCADOPAGO_REDIRECT_URI"
  export Parameters__mercadopago_redirect_uri="$MERCADOPAGO_REDIRECT_URI"
  export Parameters__mercadopago_platform_access_token="$MERCADOPAGO_PLATFORM_ACCESS_TOKEN"
  export Parameters__mercadopago_webhook_secret="$MERCADOPAGO_WEBHOOK_SECRET"
  export Parameters__mercadopago_global_fallback="false"
  export Parameters__seed_default_username="$ADMIN_USERNAME"
  export Parameters__seed_default_password="$ADMIN_PASSWORD"
  export Parameters__seed_default_role="$ADMIN_ROLE"
  export Parameters__pos_origin="$POS_ORIGIN"







  tax_param=()
  TAXES_ENABLED="$(arggon_sanitize_optional_env "${TAXES_ENABLED:-}")"
  case "${TAXES_ENABLED:-}" in
    true|false|True|False|TRUE|FALSE)
      tax_param=("Parameters__taxes-enabled=$(printf '%s' "$TAXES_ENABLED" | tr '[:upper:]' '[:lower:]')")
      echo "Tax kill-switch: Parameters__taxes-enabled=${tax_param[0]#*=}" ;;
    *) echo "Tax kill-switch: TAXES_ENABLED not set; API keeps its current default (taxes on)" ;;
  esac










  email_param=()
  EMAIL_PROVIDER="$(arggon_sanitize_optional_env "${EMAIL_PROVIDER:-}")"
  [ -z "$EMAIL_PROVIDER" ] || email_param+=("Parameters__email_provider=$EMAIL_PROVIDER")
  EMAIL_ACS_ENDPOINT="$(arggon_sanitize_optional_env "${EMAIL_ACS_ENDPOINT:-}")"
  [ -z "$EMAIL_ACS_ENDPOINT" ] || email_param+=("Parameters__email_acs_endpoint=$EMAIL_ACS_ENDPOINT")
  EMAIL_FROM_ADDRESS="$(arggon_sanitize_optional_env "${EMAIL_FROM_ADDRESS:-}")"
  [ -z "$EMAIL_FROM_ADDRESS" ] || email_param+=("Parameters__email_from_address=$EMAIL_FROM_ADDRESS")
  EMAIL_FROM_DISPLAY_NAME="$(arggon_sanitize_optional_env "${EMAIL_FROM_DISPLAY_NAME:-}")"
  [ -z "$EMAIL_FROM_DISPLAY_NAME" ] || email_param+=("Parameters__email_from_display_name=$EMAIL_FROM_DISPLAY_NAME")


  EMAIL_AZURE_CLIENT_ID="$(arggon_sanitize_optional_env "${EMAIL_AZURE_CLIENT_ID:-}")"
  [ -z "$EMAIL_AZURE_CLIENT_ID" ] || email_param+=("Parameters__azure_client_id=$EMAIL_AZURE_CLIENT_ID")
  acuse_email_flag=""
  BILLING_ACUSE_EMAIL_DELIVERY_ENABLED="$(arggon_sanitize_optional_env "${BILLING_ACUSE_EMAIL_DELIVERY_ENABLED:-}")"
  case "${BILLING_ACUSE_EMAIL_DELIVERY_ENABLED:-}" in
    true|True|TRUE) acuse_email_flag="true" ;;
    false|False|FALSE) acuse_email_flag="false" ;;
    "") ;;
    *) echo "##vso[task.logissue type=warning]BILLING_ACUSE_EMAIL_DELIVERY_ENABLED is not true/false; leaving Billing:AcuseEmailDeliveryEnabled unset." ;;
  esac
  [ -z "$acuse_email_flag" ] || email_param+=("Parameters__billing_acuse_email_delivery_enabled=$acuse_email_flag")
  constancia_email_flag=""
  BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED="$(arggon_sanitize_optional_env "${BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED:-}")"
  case "${BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED:-}" in
    true|True|TRUE) constancia_email_flag="true" ;;
    false|False|FALSE) constancia_email_flag="false" ;;
    "") ;;
    *) echo "##vso[task.logissue type=warning]BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED is not true/false; leaving Billing:ConstanciaEmailDeliveryEnabled unset." ;;
  esac
  [ -z "$constancia_email_flag" ] || email_param+=("Parameters__billing_constancia_email_delivery_enabled=$constancia_email_flag")
  [ "${#email_param[@]}" -eq 0 ] || echo "Durable email/billing config: ${#email_param[@]} parameter(s) from the variable group (values not printed)"


  cors_param=()
  [ -z "$CORS_ADDITIONAL_ORIGINS" ] || cors_param=("Parameters__cors-additional-origins=$CORS_ADDITIONAL_ORIGINS")


  domain_param=()
  [ -z "$API_CUSTOM_DOMAIN_VALUE" ] || domain_param=("Parameters__api-custom-domain=$API_CUSTOM_DOMAIN_VALUE" "Parameters__api-custom-domain-certificate=$API_CUSTOM_DOMAIN_CERT_VALUE")
  [ -z "$API_PUBLIC_HOST_PARAM" ] || domain_param+=("Parameters__api-public-host=$API_PUBLIC_HOST_PARAM")

  rollout_param=()
  [ -z "$API_PREV_REVISION" ] || rollout_param=("Parameters__api-previous-revision=$API_PREV_REVISION" "Parameters__api-release-commit=$RUN_COMMIT")








  env "Parameters__forwarded-headers-known-networks=10.0.0.0/8" \
    "Parameters__billing_public_app_base_url=$POS_ORIGIN" \
    Parameters__db_automigrate=false Parameters__db_seeddata=false \
    "Parameters__api-image-tag=$API_IMAGE_TAG" "Parameters__dataprotection-blob-uri=$DATAPROTECTION_BLOB_URI" \
    "${tax_param[@]}" "${email_param[@]}" "${cors_param[@]}" "${domain_param[@]}" "${rollout_param[@]}" "${postgres_param[@]}" \
    aspire deploy --environment production --non-interactive
)

echo "== Run post-deploy database scripts"
db_exec="$(az containerapp job start --name db-scripts --resource-group "$RG" --query name -o tsv)"
echo "db-scripts execution: $db_exec"
fi

echo "== Resolve API FQDN"
API_FQDN="$(az containerapp show -g "$RG" -n api --query properties.configuration.ingress.fqdn -o tsv)"
[ -n "$API_FQDN" ] || { echo "API FQDN not found" >&2; exit 1; }


SPA_API_BASE="${API_PUBLIC_BASE:-https://${API_FQDN}}/"


check_binding_kept() {
  [ -n "$API_CUSTOM_DOMAIN_VALUE" ] || return 0
  local bound
  bound="$(az containerapp hostname list -g "$RG" -n api --query "[].name" -o tsv | tr '[:upper:]' '[:lower:]')" \
    || { echo "##vso[task.logissue type=error]Could not list custom domains on Container App api after $1." >&2; exit 1; }
  printf '%s\n' "$bound" | grep -qxF "$API_CUSTOM_DOMAIN_VALUE" \
    || { echo "##vso[task.logissue type=error]$API_CUSTOM_DOMAIN_VALUE is no longer bound to Container App api after $1 (runbook Step 2)." >&2; exit 1; }
  echo "Custom domain $API_CUSTOM_DOMAIN_VALUE still bound after $1"
}
check_binding_kept "$([ "$API_CUTOVER" = 1 ] && echo "the hold (cutover start)" || echo "aspire deploy")"



cors_preflight() {
  local cors_host cors_origin headers acao
  for cors_host in "$@"; do
    for cors_origin in "$POS_ORIGIN" $CORS_ADDITIONAL_ORIGINS; do
      echo "Preflight from $cors_origin to $cors_host"
      headers="$(curl -sS -i -X OPTIONS -H "Origin: ${cors_origin}" -H "Access-Control-Request-Method: GET" "https://${cors_host}/")"
      printf '%s\n' "$headers" | grep -qi "^HTTP.* 204" || { printf '%s\n' "$headers"; exit 1; }

      acao="$(printf '%s\n' "$headers" | tr -d '\r' | sed -n 's/^[Aa]ccess-[Cc]ontrol-[Aa]llow-[Oo]rigin:[[:space:]]*//p' | head -1)"
      [ "$acao" = "$cors_origin" ] || { echo "CORS preflight on $cors_host: Access-Control-Allow-Origin '$acao' != '$cors_origin'" >&2; printf '%s\n' "$headers"; exit 1; }
    done
  done
}




SMOKE_HOST="$API_FQDN"
if [ "$API_ROLLOUT" = 1 ]; then

  export SMOKE_REVISION_AT_ZERO=1
  echo "== Rollout: new api revision is ready (still at 0%)"
  scripts/deploy/post-deploy-smoke.sh revision
  if [ "$API_CUTOVER" = 0 ]; then
    echo "== Rollout: new revision at 0% with label rel"
    API_NEW_REVISION="$(scripts/deploy/api-revision-rollout.sh label "$API_PREV_REVISION")"
  else

    echo "== Cutover: re-smoke the held revision $API_NEW_REVISION on its label URL before the shift"
  fi

  SMOKE_HOST="${API_FQDN%%.*}---rel.${API_FQDN#*.}"
  echo "Smoking new revision $API_NEW_REVISION on https://$SMOKE_HOST (previous $API_PREV_REVISION keeps 100%)"
  trap 'rc=$?; [ "$rc" = 0 ] || echo "##vso[task.logissue type=error]New api revision $API_NEW_REVISION failed its smokes on the label URL: traffic NOT shifted, $API_PREV_REVISION keeps 100%. Nothing to roll back (the binding and old revision are untouched)." >&2' EXIT
fi

echo "== Verify API health / database readiness"
curl -sf --max-time 15 "https://${SMOKE_HOST}/health/ready"; echo
curl -sf --max-time 15 "https://${SMOKE_HOST}/health/live"; echo

if [ "$API_ROLLOUT" = 0 ]; then
  echo "== Verify the new api revision is active and healthy"
  scripts/deploy/post-deploy-smoke.sh revision
fi

echo "== Verify CORS preflight"


if [ "$API_ROLLOUT" = 1 ]; then cors_preflight "$SMOKE_HOST"; else cors_preflight "$API_FQDN" $API_CUSTOM_DOMAIN_VALUE; fi

echo "== Verify admin account (no self-signup)"













echo "== Login smoke test"


export ADMIN_USERNAME ADMIN_PASSWORD
body="$(jq -n '{username:env.ADMIN_USERNAME,password:env.ADMIN_PASSWORD}')"
_login_dir="${TMPDIR:-/tmp}"
mkdir -p "$_login_dir"
_login_file="$(mktemp "$_login_dir/deploy-admin-login.XXXXXX")"
chmod 0600 "$_login_file"



_login_prev_exit="$(trap -p EXIT || true)"
_login_prev_body=""
if [ -n "$_login_prev_exit" ]; then
  _login_prev_body="${_login_prev_exit#trap -- \'}"
  _login_prev_body="${_login_prev_body%\' EXIT}"
fi
_login_cleanup() {
  _login_cleanup_rc=$?
  rm -f "${_login_file:-}"
  if [ -n "${_login_prev_body:-}" ]; then
    set +e
    (exit "$_login_cleanup_rc")
    eval "$_login_prev_body"
    set -e
  fi
}
trap '_login_cleanup' EXIT
code="$(curl -sS --connect-timeout 5 --max-time 15 -o "$_login_file" -w '%{http_code}' \
  -X POST -H "Content-Type: application/json" --data-binary @- \
  "https://${SMOKE_HOST}/api/auth/login" <<<"$body")" \
  || {
    rc=$?
    rm -f "$_login_file"
    echo "Admin login request failed (curl rc $rc: connection/TLS/timeout). This deploy does not create the admin via public self-signup (POST /api/stores/register). If the account is missing, provision it through an approved ops path (not by enabling MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published), then re-run." >&2
    exit 1
  }
if [ "$code" = "200" ] && grep -q '"accessToken"' "$_login_file"; then
  echo "Admin account already present; login smoke test passed"
  response="$(cat "$_login_file")"
  rm -f "$_login_file"
  _login_file=""
else
  echo "Admin login failed (HTTP $code). This deploy does not create the admin via public self-signup (POST /api/stores/register). If the account is missing, provision it through an approved ops path (not by enabling MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published), then re-run." >&2
  if [ "$code" != "200" ]; then
    cat "$_login_file" >&2
  fi
  rm -f "$_login_file"
  _login_file=""
  exit 1
fi

echo "== Logged-in read smoke test"

jq -r '.accessToken' <<<"$response" | scripts/deploy/post-deploy-smoke.sh auth-read "$SMOKE_HOST"

echo "== Unauthenticated API read is rejected (401, not the SPA fallback)"
scripts/deploy/post-deploy-smoke.sh anon-api "$SMOKE_HOST"

echo "== HSTS on API HTTPS responses"
scripts/deploy/post-deploy-smoke.sh hsts "$SMOKE_HOST"

echo "== Payment readiness (/health/ready includes mercado_pago)"
scripts/deploy/post-deploy-smoke.sh ready-mp "$SMOKE_HOST"

echo "== MercadoPago OAuth callback route (302 without code/state)"
scripts/deploy/post-deploy-smoke.sh oauth-callback "$SMOKE_HOST"

echo "== Unsigned MercadoPago webhook is rejected"
scripts/deploy/post-deploy-smoke.sh webhook-reject "$SMOKE_HOST"

if [ "$API_ROLLOUT" = 1 ] && [ "$API_SHIFT" = 0 ]; then
  trap - EXIT; unset SMOKE_REVISION_AT_ZERO


  echo "== Rollout: label smokes passed; HOLDING at 0% ($API_NEW_REVISION at 0% behind label rel, $API_PREV_REVISION keeps 100%)"
  echo "Label smokes PASSED for $API_NEW_REVISION on https://$SMOKE_HOST (this line is printed only after all of them passed)."
  echo "Held revision $API_NEW_REVISION records release commit $RUN_COMMIT (env ARGGON_RELEASE_COMMIT)."
  echo "Cutover (separate go/no-go #2, not done by this run): queue a manual master run of THIS commit $RUN_COMMIT with apiRevisionRollout=cutover (apiTrafficShift=false; apiPrevBakeMinutes=$API_BAKE_MIN, apiSecurityFix=$([ "$API_SECURITY" = 1 ] && echo true || echo false)). Dispatch the Deploy production workflow (docs/runbooks/deploy-github-actions.md) with mode=deploy, api_revision_rollout=cutover, api_traffic_shift=false and commit=$RUN_COMMIT. It refuses unless the held revision was deployed from that commit, re-smokes $API_NEW_REVISION on label rel, shifts by name ($API_PREV_REVISION -> 0%), checks the public hosts, then publishes the SPA built in that run. No workstation cutover."
  echo "Abort the hold instead (no cutover): AZURE_RESOURCE_GROUP=$RG scripts/deploy/api-revision-rollout.sh abort $API_NEW_REVISION $API_PREV_REVISION"
fi
ROLLOUT_INCOMPLETE=""
if [ "$API_ROLLOUT" = 1 ] && [ "$API_SHIFT" = 1 ]; then
  trap - EXIT; unset SMOKE_REVISION_AT_ZERO
  echo "== Rollout: label smokes passed, shift traffic to $API_NEW_REVISION (apiTrafficShift)"
  shift_rc=0; scripts/deploy/api-revision-rollout.sh shift "$API_NEW_REVISION" "$API_PREV_REVISION" || shift_rc=$?
  case "$shift_rc" in
    0) ;;
    3) ROLLOUT_INCOMPLETE="older api revisions still active after the shift (see the warnings above)" ;;
    *) exit "$shift_rc" ;;
  esac



  trap 'rc=$?; [ "$rc" = 0 ] || echo "##vso[task.logissue type=error]Public-host smoke failed AFTER the shift ($API_NEW_REVISION has 100%). Roll back now: az containerapp ingress traffic set -g $RG -n api --revision-weight $API_PREV_REVISION=100 $API_NEW_REVISION=0 (runbook Zero-percent API rollout)." >&2' EXIT
  echo "== Rollout: public hosts after the shift"
  curl -sf --max-time 15 "https://${API_FQDN}/health/ready"; echo
  curl -sf --max-time 15 "https://${API_FQDN}/health/live"; echo
  scripts/deploy/post-deploy-smoke.sh revision
  cors_preflight "$API_FQDN" $API_CUSTOM_DOMAIN_VALUE
  scripts/deploy/post-deploy-smoke.sh oauth-callback "$API_FQDN"
  scripts/deploy/post-deploy-smoke.sh webhook-reject "$API_FQDN"
  check_binding_kept "the traffic shift"
fi

if [ -n "$API_CUSTOM_DOMAIN_VALUE" ]; then
  echo "== API custom domain serves too (old FQDN checks above keep running)"
  curl -sf --max-time 15 "https://${API_CUSTOM_DOMAIN_VALUE}/health/live"; echo
  scripts/deploy/post-deploy-smoke.sh hsts "$API_CUSTOM_DOMAIN_VALUE"
  scripts/deploy/post-deploy-smoke.sh webhook-reject "$API_CUSTOM_DOMAIN_VALUE"
  scripts/deploy/post-deploy-smoke.sh oauth-callback "$API_CUSTOM_DOMAIN_VALUE"
fi

[ "$API_ROLLOUT" = 0 ] || trap - EXIT
retire_prev() {
  scripts/deploy/api-revision-rollout.sh retire "$API_PREV_REVISION" "$API_NEW_REVISION" \
    || ROLLOUT_INCOMPLETE="${ROLLOUT_INCOMPLETE:+$ROLLOUT_INCOMPLETE; }previous revision $API_PREV_REVISION not retired"
}
if [ "$API_ROLLOUT" = 1 ] && [ "$API_SHIFT" = 1 ] && [ "$API_SECURITY" = 1 ]; then
  echo "== Rollout: security fix, retire the previous revision now ($API_PREV_REVISION)"
  retire_prev
fi

echo "== MercadoPago global fallback is off"
scripts/deploy/post-deploy-smoke.sh fallback-off

if [ -n "$db_exec" ]; then
  echo "== Wait for the db-scripts job result"
  scripts/deploy/post-deploy-smoke.sh db-scripts "$db_exec"
fi

if [ "$API_ROLLOUT" = 1 ] && [ "$API_SHIFT" = 0 ]; then

  echo "== Publish WASM POS: SKIPPED (hold at 0%; the apiRevisionRollout=cutover run publishes the SPA after the shift)"
  echo "Hold complete: $API_NEW_REVISION at 0% (label rel), $API_PREV_REVISION keeps 100%, SPA unchanged"
  exit 0
fi

if [ "$API_ROLLOUT" = 0 ]; then
  SWA_ORIGIN="$SWA_ORIGIN" POS_ORIGIN="$POS_ORIGIN" SPA_API_BASE="$SPA_API_BASE" AZURE_RESOURCE_GROUP="$RG" \
    scripts/deploy/publish-spa.sh
else

  SWA_ORIGIN="$SWA_ORIGIN" POS_ORIGIN="$POS_ORIGIN" SPA_API_BASE="$SPA_API_BASE" AZURE_RESOURCE_GROUP="$RG" \
    scripts/deploy/publish-spa.sh || {
      spa_rc=$?
      if [ "$API_SECURITY" = 1 ]; then prev_state="$API_PREV_REVISION was already retired (security fix)"
      else prev_state="$API_PREV_REVISION is still ACTIVE (publicly reachable, kept for rollback): once you decide, retire it with AZURE_RESOURCE_GROUP=$RG scripts/deploy/api-revision-rollout.sh retire $API_PREV_REVISION $API_NEW_REVISION, or roll the API back with az containerapp ingress traffic set -g $RG -n api --revision-weight $API_PREV_REVISION=100 $API_NEW_REVISION=0"; fi
      echo "##vso[task.logissue type=error]SPA publish failed AFTER the API shift: the API is on $API_NEW_REVISION, the SPA is the previous one; $prev_state. The SPA goes out with the next deploy of this commit (runbook Zero-percent API rollout, Clean-up)." >&2
      exit "$spa_rc"
    }
fi

if [ "$API_ROLLOUT" = 1 ] && [ "$API_SECURITY" = 0 ]; then
  echo "== Rollout: bake window ${API_BAKE_MIN} min, then retire the previous revision $API_PREV_REVISION (rollback until then: az containerapp ingress traffic set -g $RG -n api --revision-weight $API_PREV_REVISION=100 $API_NEW_REVISION=0)"
  [ "$API_BAKE_MIN" = 0 ] || sleep "$((API_BAKE_MIN * 60))"
  retire_prev
fi
if [ -n "$ROLLOUT_INCOMPLETE" ]; then
  echo "##vso[task.logissue type=error]Release is live (API shifted, SPA published), but the revision clean-up is incomplete: $ROLLOUT_INCOMPLETE. Deactivate them by hand (runbook Zero-percent API rollout, Clean-up)." >&2
  exit 1
fi
