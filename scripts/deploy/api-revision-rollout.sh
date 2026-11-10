#!/usr/bin/env bash
# Zero-percent API rollout for the prod deploy (docs/runbooks/public-origin.md, "Zero-percent API
# rollout"). Called by deploy-prod.sh only when API_REVISION_ROLLOUT=labeled. The AppHost then
# publishes Container App api in Multiple revision mode with the current revision at 100% and the
# new (latest) revision at 0% behind the label `rel`; this helper reads and moves that split.
#
#   api-revision-rollout.sh current        read-only: print the one active api revision that serves
#                                          100% of traffic now (passed to the AppHost as
#                                          api-previous-revision). Fails unless exactly one.
#   api-revision-rollout.sh label <prev>   after aspire deploy: print the new (latest) revision once
#                                          the split is prev=100 / new=0 and `rel` is on the new
#                                          revision (adds the label with `az containerapp revision
#                                          label add` if it's missing). Never changes weights.
#   api-revision-rollout.sh shift <new> <prev>
#                                          after the label smokes pass: rel (new) = 100, prev = 0,
#                                          then verifies both weights. deploy-prod.sh runs it only
#                                          with API_TRAFFIC_SHIFT=true; otherwise it is the manual
#                                          cutover after its own go/no-go.
#
# Never disables ingress (that would drop customDomains) and never deactivates a revision, so a
# rollback is always one `az containerapp ingress traffic set` away (printed on failure).
# Inputs: AZURE_RESOURCE_GROUP (required). Test seam (scripts/tests/api-revision-rollout.test.sh):
# AZ (default az). Values from Azure are validated before they reach the log or argv.
# Exit codes: 0 ok, 1 check failed, 2 usage/invalid input.
set -euo pipefail
set +x
AZ="${AZ:-az}"
APP=api
LABEL=rel
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
RG="$AZURE_RESOURCE_GROUP"

err() { echo "##vso[task.logissue type=error]$*" >&2; exit 1; }
# Same shape the AppHost accepts for api-previous-revision (IsApiRevisionName in Program.cs).
rev_ok() { [ "${#1}" -le 64 ] && [[ "$1" =~ ^api--[a-z0-9]+(-[a-z0-9]+)*$ ]]; }
need_rev() { rev_ok "${1:-}" || { echo "##vso[task.logissue type=error]$2 is missing or not an api revision name (api--<suffix>)." >&2; exit 2; }; }
weight_of() { # <revision>: its current traffic weight (read-only), digits only
  local w
  w="$("$AZ" containerapp revision show -g "$RG" -n "$APP" --revision "$1" --query properties.trafficWeight -o tsv 2>/dev/null || true)"
  w="$(tr -cd '0-9' <<<"$w")"; printf '%s' "${w:-unknown}"
}
rollback_cmd() { echo "az containerapp ingress traffic set -g $RG -n $APP --revision-weight $1=100 $2=0"; }

cmd="${1:-}"
case "$cmd" in
  current)
    names="$("$AZ" containerapp revision list -g "$RG" -n "$APP" \
      --query "[?properties.active && properties.trafficWeight==\`100\`].name" -o tsv 2>/dev/null)" \
      || err "Could not list the revisions of Container App $APP (read-only az lookup failed); zero-percent rollout can't pick the revision to keep at 100%."
    names="$(printf '%s\n' "$names" | sed '/^[[:space:]]*$/d')"
    count="$(printf '%s' "$names" | grep -c . || true)"
    [ "$count" = 1 ] || err "Container App $APP has $count active revisions at 100% traffic (want exactly 1); zero-percent rollout needs one current revision. Check 'az containerapp ingress traffic show -g $RG -n $APP'."
    rev_ok "$names" || err "Current api revision name has an unexpected shape; refusing to use it."
    printf '%s\n' "$names" ;;
  label)
    prev="${2:-}"; need_rev "$prev" "previous revision"
    new="$("$AZ" containerapp show -g "$RG" -n "$APP" --query properties.latestRevisionName -o tsv 2>/dev/null || true)"
    rev_ok "$new" || err "Could not read the new api revision name after aspire deploy."
    [ "$new" != "$prev" ] || err "aspire deploy created no new api revision ($new is still the latest); nothing to smoke at 0%."
    pw="$(weight_of "$prev")"; nw="$(weight_of "$new")"
    echo "Traffic split: previous $prev=$pw%, new $new=$nw%" >&2
    if [ "$nw" != 0 ] || [ "$pw" != 100 ]; then
      err "Traffic is not split previous=100 / new=0 after aspire deploy (previous $prev=$pw%, new $new=$nw%). Not smoking or shifting anything; to keep the old revision on 100%: $(rollback_cmd "$prev" "$new")"
    fi
    traffic="$("$AZ" containerapp ingress traffic show -g "$RG" -n "$APP" -o json 2>/dev/null || true)"
    on_new="$(jq -r --arg l "$LABEL" --arg n "$new" '[.[]? | select(.label == $l) | select(.revisionName == $n or .latestRevision == true)] | length' <<<"$traffic" 2>/dev/null || echo 0)"
    if [ "$on_new" != 1 ]; then
      echo "Label $LABEL is not on $new yet: adding it (traffic weights unchanged)" >&2
      "$AZ" containerapp revision label add -g "$RG" -n "$APP" --label "$LABEL" --revision "$new" --yes -o none \
        || err "Could not add label $LABEL to $new. The previous revision keeps 100%."
      traffic="$("$AZ" containerapp ingress traffic show -g "$RG" -n "$APP" -o json 2>/dev/null || true)"
      on_new="$(jq -r --arg l "$LABEL" --arg n "$new" '[.[]? | select(.label == $l) | select(.revisionName == $n or .latestRevision == true)] | length' <<<"$traffic" 2>/dev/null || echo 0)"
      [ "$on_new" = 1 ] || err "Label $LABEL is still not on $new after label add. The previous revision keeps 100%."
      [ "$(weight_of "$new")" = 0 ] && [ "$(weight_of "$prev")" = 100 ] \
        || err "Traffic changed while labelling $new. Restore the old revision: $(rollback_cmd "$prev" "$new")"
    fi
    echo "New revision $new is at 0% with label $LABEL" >&2
    printf '%s\n' "$new" ;;
  shift)
    new="${2:-}"; prev="${3:-}"; need_rev "$new" "new revision"; need_rev "$prev" "previous revision"
    [ "$new" != "$prev" ] || { echo "##vso[task.logissue type=error]new and previous revision are the same." >&2; exit 2; }
    "$AZ" containerapp ingress traffic set -g "$RG" -n "$APP" --label-weight "$LABEL=100" --revision-weight "$prev=0" -o none \
      || err "Traffic shift to $new failed. Check the split now; restore the old revision with: $(rollback_cmd "$prev" "$new")"
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 100 ] && [ "$pw" = 0 ] \
      || err "After the shift the split is new $new=$nw%, previous $prev=$pw% (want 100/0). Restore the old revision with: $(rollback_cmd "$prev" "$new")"
    echo "Traffic shifted: $new=100%, $prev=0% (rollback: $(rollback_cmd "$prev" "$new"))" ;;
  *)
    echo "usage: api-revision-rollout.sh current | label <prev> | shift <new> <prev>" >&2; exit 2 ;;
esac
