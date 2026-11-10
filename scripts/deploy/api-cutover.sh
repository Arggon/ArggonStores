#!/usr/bin/env bash
# Day C cutover after a hold (docs/runbooks/public-origin.md, "Zero-percent API rollout",
# Cutover). A labeled deploy with apiTrafficShift=false prints this exact command once its label
# smokes passed. Run it only after go/no-go #2 and after confirming in that deploy log that the
# label smokes passed: this script re-checks the revision identity, NOT the label smokes.
#
#   api-cutover.sh <new> <prev> <commit>
#
# Order (Architect): 1) refuse unless this checkout is <commit> with no local changes under src/
# (the SPA must be built from the released commit); 2) api-revision-rollout.sh shift (re-checks
# rel pinned to <new> by name, <new> still latest + active + Healthy, split prev=100/new=0; then
# shifts by name and deactivates older revisions); 3) public-host checks (health, revision, CORS,
# OAuth callback, unsigned webhook, custom-domain binding; Security S3); 4) API_SECURITY_FIX=true:
# retire <prev> now; 5) publish the SPA (publish-spa.sh); 6) otherwise wait API_PREV_BAKE_MINUTES
# (default 10, 0..120) and retire <prev>. A failure before 5 never publishes the SPA.
# Env (non-secret, printed by the hold run): AZURE_RESOURCE_GROUP, API_FQDN, SPA_API_BASE,
# POS_ORIGIN, SWA_ORIGIN, optional API_CUSTOM_DOMAIN, API_PREV_BAKE_MINUTES, API_SECURITY_FIX.
# Exit codes: 0 done, 1 check failed (see the message for the traffic state), 2 usage/invalid input.
set -euo pipefail
set +x
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
RG="$AZURE_RESOURCE_GROUP"
usage() { echo "##vso[task.logissue type=error]$*" >&2; echo "usage: api-cutover.sh <new> <prev> <commit> (env: see the header)" >&2; exit 2; }
rev_ok() { [ "${#1}" -le 64 ] && [[ "$1" =~ ^api--[a-z0-9]+(-[a-z0-9]+)*$ ]]; }
host_ok() { [[ "$1" =~ ^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$ ]]; }
origin_ok() { [[ "$1" =~ ^https://[a-z0-9]([a-z0-9.-]*[a-z0-9])?(:[0-9]{1,5})?$ ]]; }
NEW="${1:-}"; PREV="${2:-}"; COMMIT="${3:-}"
rev_ok "$NEW" || usage "new revision is missing or not an api revision name."
rev_ok "$PREV" || usage "previous revision is missing or not an api revision name."
[ "$NEW" != "$PREV" ] || usage "new and previous revision are the same."
[[ "$COMMIT" =~ ^[0-9a-f]{40}$ ]] || usage "commit must be the full 40-character sha printed by the hold run."
API_FQDN="${API_FQDN:-}"; host_ok "$API_FQDN" || usage "API_FQDN must be the Container App FQDN printed by the hold run."
SPA_API_BASE="${SPA_API_BASE:-}"; origin_ok "${SPA_API_BASE%/}" && [ "${SPA_API_BASE: -1}" = / ] || usage "SPA_API_BASE must be an https origin with a trailing slash, as printed by the hold run."
POS_ORIGIN="${POS_ORIGIN:-}"; origin_ok "$POS_ORIGIN" || usage "POS_ORIGIN must be an https origin, as printed by the hold run."
SWA_ORIGIN="${SWA_ORIGIN:-}"; origin_ok "$SWA_ORIGIN" || usage "SWA_ORIGIN must be an https origin, as printed by the hold run."
DOMAIN="${API_CUSTOM_DOMAIN:-}"; [ -z "$DOMAIN" ] || host_ok "$DOMAIN" || usage "API_CUSTOM_DOMAIN must be a bare host name or empty."
case "${API_SECURITY_FIX:-false}" in true|True) SECURITY=1 ;; false|False|"") SECURITY=0 ;; *) usage "API_SECURITY_FIX must be true or false." ;; esac
BAKE="${API_PREV_BAKE_MINUTES:-10}"
[[ "$BAKE" =~ ^[0-9]{1,3}$ ]] && [ "$((10#$BAKE))" -le 120 ] || usage "API_PREV_BAKE_MINUTES must be whole minutes from 0 to 120."
BAKE="$((10#$BAKE))"

# 1) The SPA is built from this checkout: it must be the released commit, unmodified under src/.
head="$(git rev-parse HEAD 2>/dev/null || true)"
[ "$head" = "$COMMIT" ] || usage "this checkout is ${head:-not a git checkout}, not the released commit $COMMIT: git checkout --detach $COMMIT first."
[ -z "$(git status --porcelain --untracked-files=no -- src 2>/dev/null)" ] || usage "this checkout has local changes under src/; the SPA must be built from $COMMIT as released."
rollback="az containerapp ingress traffic set -g $RG -n api --revision-weight $PREV=100 $NEW=0"

# 2) Shift by name (pre-checks inside; exit 1 there = traffic not changed unless it says so).
incomplete=""
rc=0; scripts/deploy/api-revision-rollout.sh shift "$NEW" "$PREV" || rc=$?
case "$rc" in 0) ;; 3) incomplete="older api revisions still active after the shift" ;; *) exit "$rc" ;; esac

# 3) Public hosts now serve $NEW. Any failure: roll back (prev is still active), SPA not published.
trap 'rc=$?; [ "$rc" = 0 ] || echo "##vso[task.logissue type=error]Public-host check failed AFTER the shift ($NEW has 100%), SPA NOT published. Roll back now: $rollback" >&2' EXIT
export AZURE_RESOURCE_GROUP
echo "== Cutover: public hosts after the shift"
curl -sf --max-time 15 "https://${API_FQDN}/health/ready" >/dev/null
for h in "$API_FQDN" $DOMAIN; do curl -sf --max-time 15 "https://${h}/health/live" >/dev/null; done
scripts/deploy/post-deploy-smoke.sh revision
for h in "$API_FQDN" $DOMAIN; do
  for o in "$POS_ORIGIN" $([ "$SWA_ORIGIN" = "$POS_ORIGIN" ] || echo "$SWA_ORIGIN"); do
    headers="$(curl -sS -i -X OPTIONS -H "Origin: ${o}" -H "Access-Control-Request-Method: GET" "https://${h}/")"
    printf '%s\n' "$headers" | grep -qi "^HTTP.* 204" || { echo "CORS preflight from $o to $h: not 204" >&2; exit 1; }
    acao="$(printf '%s\n' "$headers" | tr -d '\r' | sed -n 's/^[Aa]ccess-[Cc]ontrol-[Aa]llow-[Oo]rigin:[[:space:]]*//p' | head -1)"
    [ "$acao" = "$o" ] || { echo "CORS preflight on $h: Access-Control-Allow-Origin is not $o" >&2; exit 1; }
    echo "CORS preflight from $o to $h: ok"
  done
  scripts/deploy/post-deploy-smoke.sh oauth-callback "$h"
  scripts/deploy/post-deploy-smoke.sh webhook-reject "$h"
done
if [ -n "$DOMAIN" ]; then
  az containerapp hostname list -g "$RG" -n api --query "[].name" -o tsv | tr '[:upper:]' '[:lower:]' | grep -qxF "$DOMAIN" \
    || { echo "##vso[task.logissue type=error]$DOMAIN is no longer bound to Container App api after the shift." >&2; exit 1; }
  echo "Custom domain $DOMAIN still bound after the shift"
fi
trap - EXIT

retire() {
  scripts/deploy/api-revision-rollout.sh retire "$PREV" "$NEW" || incomplete="${incomplete:+$incomplete; }previous revision $PREV not retired"
}
# 4) Security fix: the previous (vulnerable) revision goes now, before the SPA.
if [ "$SECURITY" = 1 ]; then echo "== Cutover: security fix, retire $PREV now"; retire; fi

# 5) SPA from this commit, only after the shift and the public-host checks passed.
SWA_ORIGIN="$SWA_ORIGIN" POS_ORIGIN="$POS_ORIGIN" SPA_API_BASE="$SPA_API_BASE" scripts/deploy/publish-spa.sh \
  || { echo "##vso[task.logissue type=error]SPA publish failed after the API cutover: the API is on $NEW, the SPA is the previous one. Re-run publish-spa.sh from $COMMIT (same env), or roll the API back: $rollback" >&2; exit 1; }

# 6) Bake window, then retire the previous revision.
if [ "$SECURITY" = 0 ]; then
  echo "== Cutover: bake window $BAKE min (until $(date -d "+$BAKE min" '+%H:%M %Z' 2>/dev/null || echo "+$BAKE min")), then retire $PREV. Rollback until then: $rollback"
  [ "$BAKE" = 0 ] || sleep "$((BAKE * 60))"
  retire
fi
if [ -n "$incomplete" ]; then
  echo "##vso[task.logissue type=error]Cutover is live (API on $NEW, SPA published) but the clean-up is incomplete: $incomplete. Deactivate by hand (runbook, Clean-up)." >&2
  exit 1
fi
echo "Cutover complete: $NEW has 100%, SPA published from $COMMIT"
