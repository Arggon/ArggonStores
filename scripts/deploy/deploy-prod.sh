#!/usr/bin/env bash
# Production deploy for ArggonStores (task-deploy-azure-pipelines). Ported 1:1 from
# the former GitHub Actions `deploy` job (.github/workflows/ci.yml, removed). Runs inside AzureCLI@2
# (az already logged in through the WIF service connection). Inputs come from the
# `arggonstores-prod` variable group as env vars; secrets are never echoed.
# DRY_RUN=1: resolve everything and check the identity/resources, but don't deploy,
# don't start the db-scripts job, and don't publish the POS.
set -euo pipefail
: "${AZURE_RESOURCE_GROUP:?}" "${AZURE_SUBSCRIPTION_ID:?}" "${AZURE_LOCATION:?}"
DRY_RUN="${DRY_RUN:-0}"
RG="$AZURE_RESOURCE_GROUP"

# #725: the deploy runs on a clean Microsoft-hosted agent. The pipeline installs the
# SDK (UseDotNet@2, global.json), Node and the Aspire CLI first; these guards keep the
# script self-sufficient if a step is skipped or the script is run elsewhere.
# ASPIRE_CLI_VERSION comes from the deploy stage variable (the single pin).
for tool in az dotnet jq curl npm; do
  command -v "$tool" >/dev/null || { echo "Required tool '$tool' not found on this agent" >&2; exit 1; }
done
if ! command -v aspire >/dev/null; then
  : "${ASPIRE_CLI_VERSION:?ASPIRE_CLI_VERSION must be set (azure-pipelines.yml deploy stage)}"
  echo "== Install Aspire CLI $ASPIRE_CLI_VERSION (not on PATH)"
  dotnet tool install -g Aspire.Cli --version "$ASPIRE_CLI_VERSION"
  export PATH="$HOME/.dotnet/tools:$PATH"
fi

echo "== Confirm Azure identity"
az account show --query "{subscription:id, user:user.name}" -o json

echo "== Resolve SWA origin"
host="$(az staticwebapp show -n arggonstores-pos -g "$RG" --query defaultHostname -o tsv)"
[ -n "$host" ] || { echo "SWA origin not found" >&2; exit 1; }
# No trailing slash: browsers send Origin without one, and ASP.NET Core CORS
# compares origins exactly.
POS_ORIGIN="https://${host}"
echo "POS_ORIGIN=$POS_ORIGIN"

# PR-B (#945) one-off rollout opt-in: PRB_PREV_REVISION=<OLD_REV> deploys the API's new
# revision at 0% (label prb) with 100% pinned to OLD_REV (docs/runbooks/app-db-role.md).
# Guard: it must be the revision that holds 100% of traffic right now. Every other
# parameter stays exactly as for a normal deploy, so the two can't diverge.
PRB_PREV_REVISION="${PRB_PREV_REVISION:-}"
prb_param=()
if [ -n "$PRB_PREV_REVISION" ]; then
  top_rev="$(az containerapp revision list -g "$RG" -n api --query "[?properties.active && properties.trafficWeight==\`100\`].name | [0]" -o tsv)"
  if [ "$top_rev" != "$PRB_PREV_REVISION" ]; then
    echo "PRB_PREV_REVISION=$PRB_PREV_REVISION is not the revision at 100% traffic (got '${top_rev}'); aborting" >&2
    exit 1
  fi
  prb_param=("Parameters__api-prev-revision=$PRB_PREV_REVISION")
  echo "PR-B rollout: new api revision at 0% (label prb), 100% pinned to $PRB_PREV_REVISION"
fi

if [ "$DRY_RUN" = "1" ]; then
  echo "== DRY RUN: checking resources only"
  az containerapp show -g "$RG" -n api --query "{name:name,fqdn:properties.configuration.ingress.fqdn}" -o json
  az containerapp job show -g "$RG" -n db-scripts --query name -o tsv
  for v in JWT_SECRET MERCADOPAGO_CLIENT_ID MERCADOPAGO_CLIENT_SECRET MERCADOPAGO_PLATFORM_ACCESS_TOKEN MERCADOPAGO_WEBHOOK_SECRET ADMIN_USERNAME ADMIN_PASSWORD ADMIN_ROLE; do
    [ -n "${!v:-}" ] && echo "  $v: set" || { echo "  $v: MISSING" >&2; exit 1; }
  done
  # #820: read-only view of pending migrations (Entra token sign-in); never applies anything.
  scripts/deploy/apply-migrations.sh list
  echo "DRY RUN OK: nothing deployed"
  exit 0
fi

# #820: build the EF migrations bundle from this commit and apply it now, signing in to
# Postgres with the service connection's Entra token. Success satisfies the #734 gate below;
# any failure (token, admin lookup, build, migration) stops the deploy (set -e). A manual
# run with the `migrationsApplied` runtime parameter (MIGRATIONS_APPLIED=yes) skips it.
if [ "${MIGRATIONS_APPLIED:-}" = "yes" ]; then
  echo "== Apply EF migrations: skipped, manual MIGRATIONS_APPLIED=yes ack (runtime parameter)"
else
  scripts/deploy/apply-migrations.sh apply
  MIGRATIONS_APPLIED=yes
  # Visible to later steps/jobs of this deploy (audit); the gate below reads the shell var.
  if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setvariable variable=MIGRATIONS_APPLIED;isOutput=true]yes"; fi
fi

# #734: the API no longer auto-migrates in prod, so a deploy must not run until the
# migrations for this release have been applied (or confirmed none are pending).
if [ "${MIGRATIONS_APPLIED:-}" != "yes" ]; then
  echo "##vso[task.logissue type=error]MIGRATIONS_APPLIED is not 'yes'. Apply pending EF migrations first (docs/runbooks/migrate-before-deploy.md), then re-run with MIGRATIONS_APPLIED=yes." >&2
  exit 1
fi
echo "Migration pre-flight: MIGRATIONS_APPLIED=yes acknowledged"

echo "== Deploy to Azure (aspire deploy)"
(
  cd aspire/ArggonStores.AppHost
  export Azure__SubscriptionId="$AZURE_SUBSCRIPTION_ID"
  export Azure__Location="$AZURE_LOCATION"
  export Azure__ResourceGroup="$RG"
  export Parameters__jwt_secret="$JWT_SECRET"
  # Per-store MercadoPago credentials (PR #217): the AppHost only carries the
  # platform-wide marketplace app credentials used for the OAuth onboarding flow.
  export Parameters__mercadopago_client_id="$MERCADOPAGO_CLIENT_ID"
  export Parameters__mercadopago_client_secret="$MERCADOPAGO_CLIENT_SECRET"
  # MercadoPago must send the OAuth code+state to the API callback (Security #724), not to a
  # POS page (the POS never forwards them). Default to the API callback on the Container App
  # FQDN; an explicit MERCADOPAGO_REDIRECT_URI still wins, but warn when it is not the callback.
  # The value must also match the Redirect URL registered on the MercadoPago app.
  MP_CALLBACK_PATH="/api/stores/settings/mercadopago/oauth/callback"
  if [ -z "${MERCADOPAGO_REDIRECT_URI:-}" ]; then
    api_fqdn="$(az containerapp show -g "$RG" -n api --query properties.configuration.ingress.fqdn -o tsv 2>/dev/null || true)"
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
  # ACA ingress re-originates requests from the environment's private space, so
  # trusting 10.0.0.0/8 is safe (bug-prod-api-revision-activationfailed-trusted-proxies).
  # (Env names with '-' can't be exported in bash; pass them through env.)
  # Tax kill-switch (bug-taxes-flag-stale-cart-order): only an explicit
  # TAXES_ENABLED=true|false from the variable group is passed (dashed key: the
  # AppHost presence guard reads Parameters:taxes-enabled). Unset, empty, or ADO's
  # unexpanded "$(TAXES_ENABLED)" = not supplied, so the API keeps its default.
  tax_param=()
  case "${TAXES_ENABLED:-}" in
    true|false|True|False|TRUE|FALSE)
      tax_param=("Parameters__taxes-enabled=$(printf '%s' "$TAXES_ENABLED" | tr '[:upper:]' '[:lower:]')")
      echo "Tax kill-switch: Parameters__taxes-enabled=${tax_param[0]#*=}" ;;
    *) echo "Tax kill-switch: TAXES_ENABLED not set; API keeps its current default (taxes on)" ;;
  esac
  # #734: prod never migrates at API startup (replicas race, long migrations fail
  # health checks). Migrations are applied beforehand as a separate, explicit step
  # (docs/runbooks/migrate-before-deploy.md); the gate above enforces the ack. The
  # AppHost parameter is required, so pass false rather than omitting it.
  # PR-B (#945): the api-prev-revision traffic pin comes only from the PRB_PREV_REVISION
  # opt-in above. A stray inherited Parameters__api-prev-revision is warned about and
  # stripped, or the new revision would land at 0% pinned to an old revision.
  if env | grep -qE '^Parameters__api[-_]prev[-_]revision='; then
    echo "WARNING: Parameters__api-prev-revision is set; ignoring it (use PRB_PREV_REVISION for the PR-B rollout)" >&2
  fi
  env -u "Parameters__api-prev-revision" -u Parameters__api_prev_revision \
    "Parameters__forwarded-headers-known-networks=10.0.0.0/8" \
    Parameters__db_automigrate=false Parameters__db_seeddata=false \
    "${tax_param[@]}" ${prb_param[@]+"${prb_param[@]}"} \
    aspire deploy --environment production --non-interactive
)

echo "== Run post-deploy database scripts"
az containerapp job start --name db-scripts --resource-group "$RG" --output json

echo "== Resolve API FQDN"
API_FQDN="$(az containerapp show -g "$RG" -n api --query properties.configuration.ingress.fqdn -o tsv)"
[ -n "$API_FQDN" ] || { echo "API FQDN not found" >&2; exit 1; }

echo "== Verify API health / database readiness"
curl -sf --max-time 15 "https://${API_FQDN}/health/ready"; echo
curl -sf --max-time 15 "https://${API_FQDN}/health/live"; echo

echo "== Verify CORS preflight"
headers="$(curl -sS -i -X OPTIONS -H "Origin: ${POS_ORIGIN}" -H "Access-Control-Request-Method: GET" "https://${API_FQDN}/")"
printf '%s\n' "$headers" | grep -qi "^HTTP.* 204" || { printf '%s\n' "$headers"; exit 1; }
printf '%s\n' "$headers" | grep -qi "^access-control-allow-origin:" || { printf '%s\n' "$headers"; exit 1; }

echo "== Provision admin account"
body="$(jq -n --arg u "$ADMIN_USERNAME" --arg p "$ADMIN_PASSWORD" '{name:"Tienda Principal",address:"Av. Principal 1",subdomain:"principal",ownerUsername:$u,ownerPassword:$p}')"
code="$(curl -sS -o /tmp/register.json -w '%{http_code}' -X POST -H "Content-Type: application/json" -d "$body" "https://${API_FQDN}/api/stores/register")"
if [ "$code" = "201" ]; then echo "Admin account created"
elif [ "$code" = "400" ] && grep -qi "already exists" /tmp/register.json; then echo "Admin account already exists (idempotent)"
else echo "Register failed (HTTP $code):" >&2; cat /tmp/register.json >&2; exit 1; fi

echo "== Login smoke test"
body="$(jq -n --arg u "$ADMIN_USERNAME" --arg p "$ADMIN_PASSWORD" '{username:$u,password:$p}')"
response="$(curl -sf -X POST -H "Content-Type: application/json" -d "$body" "https://${API_FQDN}/api/auth/login")"
echo "$response" | grep -q '"accessToken"' || { echo "Login failed" >&2; exit 1; }
echo "Login smoke test passed"

echo "== Publish WASM POS"
dotnet publish src/blazor/ArggonStores.Web -c Release -o bin/publish/pos
jq -n --arg url "https://${API_FQDN}/" '{ApiBaseUrl: $url, Features: {Marketplace: {Enabled: true}}}' \
  > bin/publish/pos/wwwroot/appsettings.Production.json
# dotnet publish pre-compresses wwwroot from the committed placeholder; SWA would
# serve those stale .br/.gz variants.
rm -f bin/publish/pos/wwwroot/appsettings.Production.json.br bin/publish/pos/wwwroot/appsettings.Production.json.gz

echo "== Deploy WASM to Static Web Apps"
npm install -g @azure/static-web-apps-cli@2.0.10
token="$(az staticwebapp secrets list -n arggonstores-pos -g "$RG" --query "properties.apiKey" -o tsv)"
[ -n "$token" ] || { echo "SWA deployment token not found" >&2; exit 1; }
swa deploy bin/publish/pos/wwwroot --env production --deployment-token "$token"

echo "== Smoke test storefront over HTTPS"
swa_host="${POS_ORIGIN%/}"; expected="https://${API_FQDN}/"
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
echo "Storefront smoke test passed"
