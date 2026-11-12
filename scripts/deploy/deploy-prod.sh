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

# Unexpanded "$(NAME)" values are treated as unset for every optional forwarded parameter
# (ADR-0013 deploy incident 2026-11-12, run 1651; see scripts/deploy/lib/optional-env.sh).
# shellcheck source=lib/optional-env.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/optional-env.sh"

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
SWA_ORIGIN="https://${host}"
echo "SWA_ORIGIN=$SWA_ORIGIN"

# Prod strictness (Security rulings 2 and 3 on #1268; fail-closed default per Security #1272).
# Checks that only warn on dev/local runs FAIL in prod. Prod is the DEFAULT: only an explicit
# DEPLOY_ENV=dev or DEPLOY_ENV=local (exact, lowercase) selects warnings, and even then an Azure
# Pipelines run (TF_BUILD set to anything) or the prod resource group forces prod. Unset, empty,
# an unknown value or a typo is prod. The resource group can only force prod, never select dev
# (there is no dev resource group), so an RG typo stays prod.
DEPLOY_IS_PROD=1
DEPLOY_ENV_VALUE="${DEPLOY_ENV:-}"
if [ -n "${TF_BUILD:-}" ]; then
  deploy_mode_why="TF_BUILD is set (Azure Pipelines run)"
elif [ "$(printf '%s' "$RG" | tr '[:upper:]' '[:lower:]')" = "arggonstoresprod" ]; then
  deploy_mode_why="resource group is the prod RG (ArggonStoresProd)"
else
  case "$DEPLOY_ENV_VALUE" in
    # Only known literals reach the log: the raw value is never echoed, so a value such as
    # '##vso[...]' can't inject an Azure Pipelines logging command.
    dev) DEPLOY_IS_PROD=0; deploy_mode_why="explicit DEPLOY_ENV=dev, no TF_BUILD, non-prod RG" ;;
    local) DEPLOY_IS_PROD=0; deploy_mode_why="explicit DEPLOY_ENV=local, no TF_BUILD, non-prod RG" ;;
    "") deploy_mode_why="DEPLOY_ENV=unset (only DEPLOY_ENV=dev|local selects warnings)" ;;
    *) deploy_mode_why="DEPLOY_ENV=other (not exactly dev or local; value not printed)" ;;
  esac
fi
echo "Deploy strictness: $([ "$DEPLOY_IS_PROD" = 1 ] && echo "prod (fail closed)" || echo "dev/local (warnings)"): $deploy_mode_why"
MP_CALLBACK_PATH="/api/stores/settings/mercadopago/oauth/callback"

# Public origin (arggonstores.com custom domain, docs/runbooks/public-origin.md). Optional
# PUBLIC_ORIGIN (non-secret, variable group arggonstores-prod; e.g. https://arggonstores.com).
# Unset, empty, or ADO's unexpanded "$(PUBLIC_ORIGIN)" = unchanged behavior: the SWA default
# origin is the public origin. When set, it becomes POS_ORIGIN (Parameters__pos_origin), which
# the AppHost wires into Cors__AllowedOrigins__0, PosSettings__StorefrontBaseUrl (MercadoPago
# back_urls) and the MercadoPago OAuth success/failure return page; the SWA default origin
# stays allowed as an additional CORS origin during the transition. The storefront smoke
# below always checks the SWA default host (it doesn't depend on custom-domain DNS).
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

# Deploy guard (audit argonstores-com §6.2/N6): a SWA custom domain bound while PUBLIC_ORIGIN is
# unset is the P0 state found on 2026-11-12: the apex serves the SPA, but Cors:AllowedOrigins only
# has the SWA default origin, so every API call from the custom domain is rejected by CORS.
# Read-only lookup, only when PUBLIC_ORIGIN did not move POS_ORIGIN off the SWA default. Warns
# loudly instead of failing closed (the item leaves the stricter option to the team): a binding can
# legitimately land before PUBLIC_ORIGIN during the cutover, and this guard is diagnostic. A failed
# lookup warns and continues too, so an az hiccup never blocks a deploy from here.
if [ "$POS_ORIGIN" = "$SWA_ORIGIN" ]; then
  echo "== Guard: SWA custom domains vs PUBLIC_ORIGIN"
  swa_default_host="$(printf '%s' "${SWA_ORIGIN#https://}" | tr '[:upper:]' '[:lower:]')"
  if swa_bound="$(az staticwebapp hostname list -n arggonstores-pos -g "$RG" --query "[].name" -o tsv 2>/dev/null)"; then
    swa_custom=""
    for h in $(printf '%s' "$swa_bound" | tr '[:upper:]' '[:lower:]'); do
      # Only DNS-shaped hostnames reach the log (no raw lookup output): anything else is reported
      # without its value so a crafted string can't inject an Azure Pipelines logging command.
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

# API custom domain (domain step 2, docs/runbooks/public-origin.md). Optional, both or neither,
# non-secret (variable group arggonstores-prod): API_CUSTOM_DOMAIN (e.g. api.arggonstores.com)
# and API_CUSTOM_DOMAIN_CERTIFICATE (name of the managed certificate Gonzalo created for it in
# the portal: Container App api > Custom domains). OFF by default: declaring the domain makes
# ACA validate its DNS (CNAME + TXT asuid) and the certificate, so set them only after the
# portal shows the domain Secured. When set, the AppHost keeps the binding on every deploy, and
# https://<domain> becomes the public API base URL: SPA ApiBaseUrl, MP webhook notification_url
# (ARGGONSTORES_API_BASE_URL) and the default MP OAuth redirect URI. The ACA default FQDN keeps
# serving (existing payments' webhooks); smoke checks run on both hosts.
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

# Container App FQDN, looked up once (read-only, sets API_FQDN_PRE; empty if the lookup fails)
# when the steps below need it before deploy.
API_FQDN_PRE=""
api_fqdn_pre() {
  [ -n "$API_FQDN_PRE" ] || API_FQDN_PRE="$(az containerapp show -g "$RG" -n api --query properties.configuration.ingress.fqdn -o tsv 2>/dev/null | tr '[:upper:]' '[:lower:]' || true)"
}

# Optional API_PUBLIC_HOST (non-secret; rollback "keep binding" mode, runbook Step 2 rollback).
# Which host is the PUBLIC API base (SPA ApiBaseUrl, webhook notification_url of new payments,
# default MP OAuth callback), independent of the binding. Unset = the custom domain when
# configured, else the Container App FQDN (unchanged). Set to the Container App FQDN while
# API_CUSTOM_DOMAIN/_CERTIFICATE stay set = the binding, DNS and cert stay, but new traffic
# moves back to the FQDN, so in-flight payments' api.* notification_url keep working.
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

# Zero-percent API rollout (docs/runbooks/public-origin.md "Zero-percent API rollout"). Set per run
# by the queue-time parameters apiRevisionRollout / apiTrafficShift (azure-pipelines.yml maps them
# on deployProd, so a variable-group value can't make it sticky). API_REVISION_ROLLOUT: unset,
# empty, "off" or ADO's unexpanded "$(API_REVISION_ROLLOUT)" = unchanged: Single revision mode, the
# new revision gets 100% at once. "labeled" = the new revision lands at 0% with label rel beside
# the current one, the API smokes run on its label URL (https://api---rel.<env domain>), and the
# deploy STOPS there with the previous revision still at 100% (Architect M1: the cutover is its
# own go/no-go). API_TRAFFIC_SHIFT=true (separate explicit opt-in, default false, labeled only)
# then shifts 100% to the new revision after the label smokes pass. Anything else stops here,
# before anything changes.
# "cutover" (Security S7: the Day C cutover after a hold, as its own pipeline run under the same
# service connection and environment approval) deploys nothing: it finds the held revision (rel
# pinned by name) and the one at 100%, refuses unless the held revision was deployed from THIS
# run's commit (BUILD_SOURCEVERSION vs the revision's ARGGON_RELEASE_COMMIT), re-runs the label
# smokes, then shifts, checks the public hosts and publishes the SPA built by this run.
# Hold (labeled, no shift) changes nothing user-facing: the SPA is NOT published (Architect); it is
# published only after a successful shift, by this run (apiTrafficShift) or by the cutover run.
# After a shift every active revision except new and previous is deactivated
# (Security S2), and the previous one after API_PREV_BAKE_MINUTES (apiPrevBakeMinutes, default 10,
# 0..120) once the SPA is published, or right after the public-host smokes with API_SECURITY_FIX=true
# (apiSecurityFix, default false; for a release that fixes a vulnerability).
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
# The commit this run builds and deploys. A labeled deploy records it on the new revision (AppHost
# env ARGGON_RELEASE_COMMIT); a cutover run must be the same commit. In Azure Pipelines it is
# BUILD_SOURCEVERSION, and the checkout must match it. Security P3-1: the guard runs on EVERY prod
# run (any rollout mode, including off), and on every labeled/cutover run; only an explicit
# dev/local off run skips it. Fails closed on an empty BUILD_SOURCEVERSION under TF_BUILD and on an
# unreadable checkout HEAD (Architect H4 / Security N2).
RUN_COMMIT=""
if [ "$DEPLOY_IS_PROD" = 1 ] || [ "$API_ROLLOUT" = 1 ]; then
  RUN_COMMIT="$(bash scripts/deploy/check-run-commit.sh)" || exit 1
fi
if [ "$API_ROLLOUT" = 1 ]; then
  echo "Previous revision after a shift: $([ "$API_SECURITY" = 1 ] && echo 'deactivated right after the public-host smokes (security fix)' || echo "deactivated after a ${API_BAKE_MIN}-minute bake window")"
fi

# Binding-loss guard (Reviewer L8, runbook "Binding-loss rule"): aspire deploy REMOVES any custom
# domain on Container App api that this deploy doesn't declare (portal-made too). Read-only
# lookup before migrations: stop on a confirmed mismatch unless API_CUSTOM_DOMAIN_REMOVE=yes
# acknowledges the removal. If the lookup itself fails, prod fails closed (deploy stops) unless
# API_CUSTOM_DOMAIN_REMOVE=yes or the break-glass API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes is set;
# only dev/local runs warn and continue (see the else branch below).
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
  # Lookup failed: the guard can't confirm anything. Prod fails closed (Architect M2 / Security
  # ruling 3) unless a deliberate removal (API_CUSTOM_DOMAIN_REMOVE=yes) or the break-glass
  # API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes (exact literals) is set; each bypass is logged loudly.
  # Dev/local only warns.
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

# Unexpanded ADO macro (audit N7): when MERCADOPAGO_REDIRECT_URI is not defined in the variable
# group, Azure Pipelines substitutes the literal "$(MERCADOPAGO_REDIRECT_URI)". Treat that and ""
# as unset (same guard as PUBLIC_ORIGIN above), BEFORE the Security-ruling-2 check and the
# derivation below, so the callback is derived from the public API host instead of failing the
# gate or deploying the literal as an invalid OAuth callback.
case "${MERCADOPAGO_REDIRECT_URI:-}" in
  ""|'$(MERCADOPAGO_REDIRECT_URI)') MERCADOPAGO_REDIRECT_URI="" ;;
esac

# Explicit MERCADOPAGO_REDIRECT_URI vs the public API host (Security ruling 2): the OAuth
# __Host- nonce cookie is set on the host the SPA starts the flow on (the public API base), so
# the callback must come back to that same host. Prod fails before migrations; dev/local warns.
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

# Pre-deploy gate (Architect, #1267 B1): with PUBLIC_ORIGIN set, this deploy also makes the SPA
# send visitors on the SWA default host to the public origin (set-canonical-origin.sh below), and
# MP returns / OAuth returns land there. So the public origin must already serve the SPA over
# HTTPS with a valid certificate (SWA custom domain Ready + apex DNS), or the SWA host becomes a
# dead end. Read-only; fails closed before migrations or anything else changes. curl verifies
# the certificate (no -k).
if [ "$POS_ORIGIN" != "$SWA_ORIGIN" ]; then
  # The redirect target and SWA host are hard-coded in canonical-host.js (Security ruling):
  # PUBLIC_ORIGIN and this SWA host must match them, checked before anything changes.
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

# Zero-percent rollout: the revision serving 100% now (read-only) stays at 100% through the deploy.
# Looked up before migrations so a failed lookup changes nothing.
API_PREV_REVISION=""
if [ "$API_ROLLOUT" = 1 ]; then
  echo "== Rollout: current api revision (read-only)"
  API_PREV_REVISION="$(scripts/deploy/api-revision-rollout.sh current)"
  echo "Current api revision (kept at 100% until the label smokes pass): $API_PREV_REVISION"
fi
API_NEW_REVISION=""
if [ "$API_CUTOVER" = 1 ]; then
  # Security S7: the held revision must come from this run's commit, or nothing changes.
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

if [ "$DRY_RUN" = "1" ]; then
  echo "== DRY RUN: checking resources only"
  # DRY_RUN never changes revision mode, traffic or labels.
  [ "$API_CUTOVER" = 0 ] || echo "DRY RUN: a real cutover run would re-smoke $API_NEW_REVISION on label rel, shift it to 100% from $API_PREV_REVISION by name, check the public hosts, publish the SPA, then retire $API_PREV_REVISION"
  [ "$API_ROLLOUT" = 0 ] || [ "$API_CUTOVER" = 1 ] || echo "DRY RUN: a real run would add the new api revision at 0% (label rel) beside $API_PREV_REVISION; traffic unchanged; after the label smokes: $([ "$API_SHIFT" = 1 ] && echo 'shift 100% to it, then publish the SPA' || echo "hold at 0% ($API_PREV_REVISION keeps 100%, SPA not published)")"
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
if [ "$API_CUTOVER" = 1 ]; then
  # The hold run applied this commit's migrations; `verify` below proves none are pending.
  echo "== Apply EF migrations: skipped (cutover: applied by the hold run of this commit)"
  MIGRATIONS_APPLIED=yes
elif [ "${MIGRATIONS_APPLIED:-}" = "yes" ]; then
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
# Smoke gap: on both paths (auto apply or manual MIGRATIONS_APPLIED=yes ack), prod's last applied
# migration must be this commit's newest one, with none pending, before aspire deploy.
scripts/deploy/apply-migrations.sh verify

db_exec=""
if [ "$API_CUTOVER" = 0 ]; then
# Existing PostgreSQL server (ADR-0013, Chile Central cutover). Optional non-secret variable
# group value; ADO renders unexpanded "$(NAME)" when undefined, and an empty value keeps the
# pre-cutover behaviour (the AppHost provisions/updates the server itself).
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
  # Per-store MercadoPago credentials (PR #217): the AppHost only carries the
  # platform-wide marketplace app credentials used for the OAuth onboarding flow.
  export Parameters__mercadopago_client_id="$MERCADOPAGO_CLIENT_ID"
  export Parameters__mercadopago_client_secret="$MERCADOPAGO_CLIENT_SECRET"
  # MercadoPago must send the OAuth code+state to the API callback (Security #724), not to a
  # POS page (the POS never forwards them). Default to the API callback on the Container App
  # FQDN (or the public API host, step 2); an explicit MERCADOPAGO_REDIRECT_URI still wins
  # (checked against the public API host before migrations, above). The value must also match
  # the Redirect URL registered on the MercadoPago app.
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
  # ACA ingress re-originates requests from the environment's private space, so
  # trusting 10.0.0.0/8 is safe (bug-prod-api-revision-activationfailed-trusted-proxies).
  # (Env names with '-' can't be exported in bash; pass them through env.)
  # Tax kill-switch (bug-taxes-flag-stale-cart-order): only an explicit
  # TAXES_ENABLED=true|false from the variable group is passed (dashed key: the
  # AppHost presence guard reads Parameters:taxes-enabled). Unset, empty, or ADO's
  # unexpanded "$(TAXES_ENABLED)" = not supplied, so the API keeps its default.
  tax_param=()
  TAXES_ENABLED="$(arggon_sanitize_optional_env "${TAXES_ENABLED:-}")"
  case "${TAXES_ENABLED:-}" in
    true|false|True|False|TRUE|FALSE)
      tax_param=("Parameters__taxes-enabled=$(printf '%s' "$TAXES_ENABLED" | tr '[:upper:]' '[:lower:]')")
      echo "Tax kill-switch: Parameters__taxes-enabled=${tax_param[0]#*=}" ;;
    *) echo "Tax kill-switch: TAXES_ENABLED not set; API keeps its current default (taxes on)" ;;
  esac
  # Durable email/billing config (task-email-billing-config-durable-deploy): the AppHost is
  # authoritative for the API Container App env, so these values must come from the
  # `arggonstores-prod` variable group on every deploy — a manual `az containerapp update` is
  # wiped by the next `aspire deploy` (ArggonManager/docs/runbooks/payment-prod-verification.md).
  # Pass a key ONLY when the group defines a usable value: unset, empty, or ADO's unexpanded
  # "$(NAME)" literal is omitted, so the AppHost injects nothing and current behavior is unchanged.
  # Booleans are normalized to lower-case true/false (any other value is ignored, keeping the
  # fail-closed default); values themselves are never echoed. Keep the literal
  # `Parameters__<key>=$<VAR>` form: AppHostPublishAutoMigrateTests parses these lines to replay
  # the prod parameters (a helper call would hide the key from the parser; see bug-... contract test).
  email_param=()
  EMAIL_PROVIDER="$(arggon_sanitize_optional_env "${EMAIL_PROVIDER:-}")"
  [ -z "$EMAIL_PROVIDER" ] || email_param+=("Parameters__email_provider=$EMAIL_PROVIDER")
  EMAIL_ACS_ENDPOINT="$(arggon_sanitize_optional_env "${EMAIL_ACS_ENDPOINT:-}")"
  [ -z "$EMAIL_ACS_ENDPOINT" ] || email_param+=("Parameters__email_acs_endpoint=$EMAIL_ACS_ENDPOINT")
  EMAIL_FROM_ADDRESS="$(arggon_sanitize_optional_env "${EMAIL_FROM_ADDRESS:-}")"
  [ -z "$EMAIL_FROM_ADDRESS" ] || email_param+=("Parameters__email_from_address=$EMAIL_FROM_ADDRESS")
  EMAIL_FROM_DISPLAY_NAME="$(arggon_sanitize_optional_env "${EMAIL_FROM_DISPLAY_NAME:-}")"
  [ -z "$EMAIL_FROM_DISPLAY_NAME" ] || email_param+=("Parameters__email_from_display_name=$EMAIL_FROM_DISPLAY_NAME")
  # EMAIL_AZURE_CLIENT_ID (pipeline maps it from the group's AZURE_CLIENT_ID): the ACA env name is
  # AZURE_CLIENT_ID, but the agent env must not set that name or it could steer the deploy identity.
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
  # Transition CORS origins (PUBLIC_ORIGIN above): dashed key, read by the AppHost presence
  # guard (Parameters:cors-additional-origins). Not passed at all when PUBLIC_ORIGIN is unset.
  cors_param=()
  [ -z "$CORS_ADDITIONAL_ORIGINS" ] || cors_param=("Parameters__cors-additional-origins=$CORS_ADDITIONAL_ORIGINS")
  # API custom domain (step 2): dashed keys, read by the AppHost presence guard. Not passed when unset.
  # Keep-binding mode (API_PUBLIC_HOST = FQDN) also passes api-public-host.
  domain_param=()
  [ -z "$API_CUSTOM_DOMAIN_VALUE" ] || domain_param=("Parameters__api-custom-domain=$API_CUSTOM_DOMAIN_VALUE" "Parameters__api-custom-domain-certificate=$API_CUSTOM_DOMAIN_CERT_VALUE")
  [ -z "$API_PUBLIC_HOST_PARAM" ] || domain_param+=("Parameters__api-public-host=$API_PUBLIC_HOST_PARAM")
  # Zero-percent rollout: dashed key, read by the AppHost presence guard. Not passed when off.
  rollout_param=()
  [ -z "$API_PREV_REVISION" ] || rollout_param=("Parameters__api-previous-revision=$API_PREV_REVISION" "Parameters__api-release-commit=$RUN_COMMIT")
  # Billing email deep links (task-billing-email-deeplink-public-base): Billing:PublicAppBaseUrl
  # makes the acuse/constancia "Mi suscripción" link absolute on the public origin (the SPA route
  # is /inventory/subscription). POS_ORIGIN is the effective public origin in every mode (the SWA
  # default origin or PUBLIC_ORIGIN), so it is always safe to pass.
  # #734: prod never migrates at API startup (replicas race, long migrations fail
  # health checks). Migrations are applied beforehand as a separate, explicit step
  # (docs/runbooks/migrate-before-deploy.md); the gate above enforces the ack. The
  # AppHost parameter is required, so pass false rather than omitting it.
  env "Parameters__forwarded-headers-known-networks=10.0.0.0/8" \
    "Parameters__billing_public_app_base_url=$POS_ORIGIN" \
    Parameters__db_automigrate=false Parameters__db_seeddata=false \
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
# The SPA calls the API on its public base URL: the custom domain when configured (step 2),
# else the Container App FQDN.
SPA_API_BASE="${API_PUBLIC_BASE:-https://${API_FQDN}}/"

# Binding check after aspire deploy (read-only): the custom domain this deploy declares is still bound.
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

# CORS preflight from every allowed origin (the public origin and, during the transition, the SWA
# default origin) to each given API host.
cors_preflight() {
  local cors_host cors_origin headers acao
  for cors_host in "$@"; do
    for cors_origin in "$POS_ORIGIN" $CORS_ADDITIONAL_ORIGINS; do
      echo "Preflight from $cors_origin to $cors_host"
      headers="$(curl -sS -i -X OPTIONS -H "Origin: ${cors_origin}" -H "Access-Control-Request-Method: GET" "https://${cors_host}/")"
      printf '%s\n' "$headers" | grep -qi "^HTTP.* 204" || { printf '%s\n' "$headers"; exit 1; }
      # Exact echo of the tested origin (Security P3): not "*", not another allowed origin.
      acao="$(printf '%s\n' "$headers" | tr -d '\r' | sed -n 's/^[Aa]ccess-[Cc]ontrol-[Aa]llow-[Oo]rigin:[[:space:]]*//p' | head -1)"
      [ "$acao" = "$cors_origin" ] || { echo "CORS preflight on $cors_host: Access-Control-Allow-Origin '$acao' != '$cors_origin'" >&2; printf '%s\n' "$headers"; exit 1; }
    done
  done
}

# SMOKE_HOST is where the API smokes below run. Direct rollout: the Container App FQDN (the new
# revision already has 100%). Labeled rollout: the new revision's label URL while it is still at
# 0%; any failure from here to the shift exits non-zero with the previous revision on 100%.
SMOKE_HOST="$API_FQDN"
if [ "$API_ROLLOUT" = 1 ]; then
  # Smoke failures say the old revision still has 100% (post-deploy-smoke.sh rollback hint).
  export SMOKE_REVISION_AT_ZERO=1
  echo "== Rollout: new api revision is ready (still at 0%)"
  scripts/deploy/post-deploy-smoke.sh revision
  if [ "$API_CUTOVER" = 0 ]; then
    echo "== Rollout: new revision at 0% with label rel"
    API_NEW_REVISION="$(scripts/deploy/api-revision-rollout.sh label "$API_PREV_REVISION")"
  else
    # Cutover: never re-pin; `shift` below refuses unless rel is still pinned to the held revision.
    echo "== Cutover: re-smoke the held revision $API_NEW_REVISION on its label URL before the shift"
  fi
  # Label URL: <app>---<label>.<environment domain> (three dashes).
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
# Direct rollout: the Container App FQDN and, when bound, the custom domain. Labeled rollout: the
# label URL now; the public hosts after the shift.
if [ "$API_ROLLOUT" = 1 ]; then cors_preflight "$SMOKE_HOST"; else cors_preflight "$API_FQDN" $API_CUSTOM_DOMAIN_VALUE; fi

echo "== Verify admin account (no self-signup)"
# Do not POST /api/stores/register. Public self-signup is not a provisioning path:
# since #1004 the body this script used is rejected (acceptTerms/acceptDpa
# required), and #1299 closes the endpoint (MerchantAgreement.SelfSignupClosed).
# Legal #1299 condition 3 / Security #1299 P2-2: do not record draft Merchant
# Agreement / Terms / DPA acceptances (no acceptTerms/acceptDpa, no acceptance
# rows) and never set or toggle MerchantAgreement__SelfSignupEnabled or
# MerchantAgreement__Published (#1305) in any letter case, not even briefly
# during the deploy window. Prod seed stays off
# (Parameters__db_seeddata=false). The admin must already exist; the login
# smoke test below is the existence and credential check and is what the
# post-deploy smokes use. If login fails, this deploy stops. Do not create
# the account via register.

echo "== Login smoke test"
# Keep the admin password off every command line (Reviewer L2 / Security P3-1):
# jq reads it from the environment, curl reads the JSON body from stdin.
export ADMIN_USERNAME ADMIN_PASSWORD
body="$(jq -n '{username:env.ADMIN_USERNAME,password:env.ADMIN_PASSWORD}')"
_login_dir="${TMPDIR:-/tmp}"
mkdir -p "$_login_dir"
_login_file="$(mktemp "$_login_dir/deploy-admin-login.XXXXXX")"
chmod 0600 "$_login_file"
# Security P3-3: unlink the 0600 login temp file on any exit. Chain onto an
# existing EXIT trap (labeled rollout's "traffic NOT shifted") so we don't
# replace it. Reviewer L1: a curl transport failure must not leave the file.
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
# The token goes to the helper on stdin only (never argv).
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
  # Hold (default for labeled): no traffic change. The cutover is a separate, explicit step after
  # its own go/no-go (runbook "Zero-percent API rollout", Cutover).
  echo "== Rollout: label smokes passed; HOLDING at 0% ($API_NEW_REVISION at 0% behind label rel, $API_PREV_REVISION keeps 100%)"
  echo "Label smokes PASSED for $API_NEW_REVISION on https://$SMOKE_HOST (this line is printed only after all of them passed)."
  echo "Held revision $API_NEW_REVISION records release commit $RUN_COMMIT (env ARGGON_RELEASE_COMMIT)."
  echo "Cutover (separate go/no-go #2, not done by this run): queue a manual master run of THIS commit $RUN_COMMIT with apiRevisionRollout=cutover (apiTrafficShift=false; apiPrevBakeMinutes=$API_BAKE_MIN, apiSecurityFix=$([ "$API_SECURITY" = 1 ] && echo true || echo false)). It refuses unless the held revision was deployed from that commit, re-smokes $API_NEW_REVISION on label rel, shifts by name ($API_PREV_REVISION -> 0%), checks the public hosts, then publishes the SPA built in that run. Pin the commit when queuing (Run pipeline > Commit, or the Runs API resources.repositories.self.version; runbook \"Queuing at the held commit\"); if master moved and the pin is not honoured, the cutover refuses with nothing changed. No workstation cutover."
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
  # MercadoPago OAuth callbacks and webhooks reach whichever revision has 100%: smoke them on the
  # public hosts now that it is the new one. A failure here leaves the new revision on 100%; the
  # rollback command is printed below and in the runbook.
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
# Public-host checks done: later failures (SWA publish) are not about the API rollout.
[ "$API_ROLLOUT" = 0 ] || trap - EXIT
retire_prev() { # deactivate the previous revision (Security S2); a failure fails the run at the end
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
  # Hold: nothing user-facing changes (Architect). The SPA is published by the cutover, after the shift.
  echo "== Publish WASM POS: SKIPPED (hold at 0%; the apiRevisionRollout=cutover run publishes the SPA after the shift)"
  echo "Hold complete: $API_NEW_REVISION at 0% (label rel), $API_PREV_REVISION keeps 100%, SPA unchanged"
  exit 0
fi

if [ "$API_ROLLOUT" = 0 ]; then
  SWA_ORIGIN="$SWA_ORIGIN" POS_ORIGIN="$POS_ORIGIN" SPA_API_BASE="$SPA_API_BASE" AZURE_RESOURCE_GROUP="$RG" \
    scripts/deploy/publish-spa.sh
else
  # Security S8: after the shift a failed SPA publish must still say which revision to retire.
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
