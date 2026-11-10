#!/usr/bin/env bash
# Zero-percent API rollout for the prod deploy (docs/runbooks/public-origin.md, "Zero-percent API
# rollout"). Called by deploy-prod.sh only when API_REVISION_ROLLOUT=labeled or cutover (the Day C
# pipeline cutover after a hold). The AppHost publishes Container App api in
# Multiple revision mode with the current revision at 100% and the new (latest) revision at 0%
# behind the label `rel`; this helper pins that label to the new revision BY NAME and moves the
# split by revision name only (Security S1: never by label or latestRevision).
#
#   api-revision-rollout.sh current        read-only: print the one active api revision that serves
#                                          100% of traffic now (passed to the AppHost as
#                                          api-previous-revision). Fails unless exactly one. Warns
#                                          when more than two revisions are active (Security S2).
#   api-revision-rollout.sh label <prev>   after aspire deploy: check the split is prev=100 / new=0,
#                                          then pin `rel` to the new revision by name (`az containerapp
#                                          revision label add --revision <new>`) and print <new>.
#                                          Never changes weights.
#   api-revision-rollout.sh held           read-only: print the revision `rel` is pinned to by name
#                                          (the held revision of a hold run). Fails unless exactly
#                                          one rel entry names a revision.
#   api-revision-rollout.sh commit-of <rev>
#                                          read-only: print the commit the revision was deployed
#                                          from (env ARGGON_RELEASE_COMMIT, set by the AppHost on a
#                                          labeled deploy). Fails when missing or not a full sha.
#   api-revision-rollout.sh shift <new> <prev>
#                                          the cutover. First re-checks (read-only) that <new> is the
#                                          revision that was smoked: `rel` is pinned to <new> by name
#                                          and to nothing else, <new> is still the latest revision
#                                          (no revision was created during a hold), <new> is active and
#                                          Healthy, and the split is still prev=100 / new=0. Any
#                                          mismatch exits 1 with no traffic change. Then sets
#                                          <new>=100 <prev>=0 by name, verifies both weights, and
#                                          deactivates every other active revision (Security S2;
#                                          <prev> stays active for the bake window, see `retire`).
#                                          It does NOT re-run or re-check the label smokes.
#   api-revision-rollout.sh retire <prev> <new>
#                                          after the bake window (or at once for a security fix):
#                                          deactivate <prev> once <new>=100 and <prev>=0.
#   api-revision-rollout.sh abort <new> <prev>
#                                          end a hold without cutover: <new> must still be at 0% and
#                                          <prev> at 100%; removes label rel and deactivates <new> so
#                                          the unapproved code is no longer reachable (Security S4).
#
# Never disables ingress (that would drop customDomains). Every failure prints the restore command.
# Inputs: AZURE_RESOURCE_GROUP (required). Test seam (scripts/tests/api-revision-rollout.test.sh):
# AZ (default az). Values from Azure are validated before they reach the log or argv.
# Exit codes: 0 ok, 1 check failed (no traffic change unless the message says so), 2 usage/invalid
# input, 3 shift done and verified but the clean-up of older revisions is incomplete (warnings).
set -euo pipefail
set +x
AZ="${AZ:-az}"
APP=api
LABEL=rel
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
RG="$AZURE_RESOURCE_GROUP"

err() { echo "##vso[task.logissue type=error]$*" >&2; exit 1; }
warn() { echo "##vso[task.logissue type=warning]$*" >&2; }
# Same shape the AppHost accepts for api-previous-revision (IsApiRevisionName in Program.cs).
rev_ok() { [ "${#1}" -le 64 ] && [[ "$1" =~ ^api--[a-z0-9]+(-[a-z0-9]+)*$ ]]; }
need_rev() { rev_ok "${1:-}" || { echo "##vso[task.logissue type=error]$2 is missing or not an api revision name (api--<suffix>)." >&2; exit 2; }; }
weight_of() { # <revision>: its current traffic weight (read-only), digits only
  local w
  w="$("$AZ" containerapp revision show -g "$RG" -n "$APP" --revision "$1" --query properties.trafficWeight -o tsv 2>/dev/null || true)"
  w="$(tr -cd '0-9' <<<"$w")"; printf '%s' "${w:-unknown}"
}
latest_name() { "$AZ" containerapp show -g "$RG" -n "$APP" --query properties.latestRevisionName -o tsv 2>/dev/null | tr -cd 'a-z0-9-' || true; }
traffic_json() { "$AZ" containerapp ingress traffic show -g "$RG" -n "$APP" -o json 2>/dev/null || true; }
# Traffic entries carrying label rel: "<n>" = how many, and the revisionName of each ("latest" for
# an entry that follows latestRevision instead of naming a revision).
label_targets() { jq -r --arg l "$LABEL" '[.[]? | select(.label == $l) | (.revisionName // (if .latestRevision == true then "latest" else "none" end))] | join(" ")' <<<"$1" 2>/dev/null || echo "unreadable"; }
pinned_to() { # <traffic-json> <revision>: true when rel is on exactly one entry, named <revision>
  [ "$(label_targets "$1")" = "$2" ]
}
active_revisions() { "$AZ" containerapp revision list -g "$RG" -n "$APP" --query "[?properties.active].name" -o tsv 2>/dev/null; }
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
    # Security S2: every active revision answers on its own public revision URL, whatever its weight.
    if active="$(active_revisions)"; then
      n_active="$(printf '%s\n' "$active" | grep -c . || true)"
      [ "$n_active" -le 2 ] || warn "Container App $APP has $n_active active revisions (want at most 2: current + previous during its bake window). Every active revision is publicly reachable on its revision URL even at 0%. Deactivate the extra ones (az containerapp revision deactivate -g $RG -n $APP --revision <name>); the next shift also does it."
    else
      warn "Could not list the active revisions of Container App $APP (read-only); the more-than-two-active check was skipped."
    fi
    printf '%s\n' "$names" ;;
  label)
    prev="${2:-}"; need_rev "$prev" "previous revision"
    new="$(latest_name)"
    rev_ok "$new" || err "Could not read the new api revision name after aspire deploy."
    [ "$new" != "$prev" ] || err "aspire deploy created no new api revision ($new is still the latest); nothing to smoke at 0%."
    pw="$(weight_of "$prev")"; nw="$(weight_of "$new")"
    echo "Traffic split: previous $prev=$pw%, new $new=$nw%" >&2
    if [ "$nw" != 0 ] || [ "$pw" != 100 ]; then
      err "Traffic is not split previous=100 / new=0 after aspire deploy (previous $prev=$pw%, new $new=$nw%). Not smoking or shifting anything; to keep the old revision on 100%: $(rollback_cmd "$prev" "$new")"
    fi
    # Security S1: the AppHost puts rel on the latestRevision entry, which would follow any revision
    # created later. Pin it to $new by name (moves the label off any other entry).
    if pinned_to "$(traffic_json)" "$new"; then
      echo "Label $LABEL already pinned to $new by name" >&2
    else
      echo "Pinning label $LABEL to $new by name (traffic weights unchanged)" >&2
      "$AZ" containerapp revision label add -g "$RG" -n "$APP" --label "$LABEL" --revision "$new" --yes -o none \
        || err "Could not add label $LABEL to $new. The previous revision keeps 100%."
      t="$(traffic_json)"
      pinned_to "$t" "$new" || err "Label $LABEL is not pinned to $new alone after label add (label on: $(label_targets "$t" | tr -cd 'a-z0-9- ')). The previous revision keeps 100%."
    fi
    [ "$(weight_of "$new")" = 0 ] && [ "$(weight_of "$prev")" = 100 ] \
      || err "Traffic changed while labelling $new. Restore the old revision: $(rollback_cmd "$prev" "$new")"
    echo "New revision $new is at 0% with label $LABEL (pinned by name)" >&2
    printf '%s\n' "$new" ;;
  held)
    t="$(traffic_json)"
    held="$(label_targets "$t" | tr -cd 'a-z0-9- ')"
    rev_ok "$held" || err "No held revision: label $LABEL is not pinned by name to exactly one api revision (label on: ${held:-nothing}). Run a hold (apiRevisionRollout=labeled) first."
    printf '%s\n' "$held" ;;
  commit-of)
    rev="${2:-}"; need_rev "$rev" "revision"
    c="$("$AZ" containerapp revision show -g "$RG" -n "$APP" --revision "$rev" \
      --query "properties.template.containers[0].env[?name=='ARGGON_RELEASE_COMMIT'].value | [0]" -o tsv 2>/dev/null || true)"
    c="$(tr -cd '0-9a-f' <<<"$c")"
    [[ "$c" =~ ^[0-9a-f]{40}$ ]] || err "Revision $rev has no recorded release commit (env ARGGON_RELEASE_COMMIT); it was not deployed by a labeled run of this pipeline."
    printf '%s\n' "$c" ;;
  shift)
    new="${2:-}"; prev="${3:-}"; need_rev "$new" "new revision"; need_rev "$prev" "previous revision"
    [ "$new" != "$prev" ] || { echo "##vso[task.logissue type=error]new and previous revision are the same." >&2; exit 2; }
    refuse() { err "Cutover refused, traffic NOT changed ($prev keeps its traffic): $*"; }
    # Security S1: re-check that $new is still the revision that was smoked before moving traffic.
    t="$(traffic_json)"
    targets="$(label_targets "$t" | tr -cd 'a-z0-9- ')"
    pinned_to "$t" "$new" || refuse "label $LABEL is not pinned to $new alone (label on: ${targets:-nothing}). Re-run the deploy, or re-pin and re-smoke the label URL first."
    latest="$(latest_name)"
    [ "$latest" = "$new" ] || refuse "the latest api revision is now ${latest:-unknown}, not $new: a revision was created after the smokes (e.g. during a hold). Smoke the revision you want live before shifting."
    info="$("$AZ" containerapp revision show -g "$RG" -n "$APP" --revision "$new" --query "[properties.active, properties.healthState]" -o tsv 2>/dev/null || true)"
    active="$(sed -n 1p <<<"$info" | tr -cd 'A-Za-z')"; health="$(sed -n 2p <<<"$info" | tr -cd 'A-Za-z')"
    [ "$active" = true ] && [ "$health" = Healthy ] || refuse "$new is not active and Healthy (active=${active:-unknown}, health=${health:-unknown})."
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 0 ] && [ "$pw" = 100 ] || refuse "the split is not previous=100 / new=0 (previous $prev=$pw%, new $new=$nw%)."
    echo "Pre-shift checks passed: $LABEL pinned to $new, $new is the latest revision, active and Healthy, $prev=100% / $new=0%" >&2
    "$AZ" containerapp ingress traffic set -g "$RG" -n "$APP" --revision-weight "$new=100" "$prev=0" -o none \
      || err "Traffic shift to $new failed. Check the split now; restore the old revision with: $(rollback_cmd "$prev" "$new")"
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 100 ] && [ "$pw" = 0 ] \
      || err "After the shift the split is new $new=$nw%, previous $prev=$pw% (want 100/0). Restore the old revision with: $(rollback_cmd "$prev" "$new")"
    echo "Traffic shifted: $new=100%, $prev=0% (rollback: $(rollback_cmd "$prev" "$new"))"
    # Security S2: older revisions stay publicly reachable while active. Keep only $new and $prev.
    incomplete=0
    if active="$(active_revisions)"; then
      # Security S9: one name per line, quoted, never word-split or globbed. Security N1: the list is
      # read on fd 3, so an az call in the loop that reads stdin can't swallow the remaining names.
      while IFS= read -r r <&3; do
        [ -n "$r" ] || continue
        [ "$r" = "$new" ] || [ "$r" = "$prev" ] && continue
        rev_ok "$r" || { warn "Skipping an active revision with an unexpected name shape; check 'az containerapp revision list -g $RG -n $APP'."; incomplete=1; continue; }
        w="$(weight_of "$r")"
        [ "$w" = 0 ] || { warn "Not deactivating $r: it has $w% traffic."; incomplete=1; continue; }
        if "$AZ" containerapp revision deactivate -g "$RG" -n "$APP" --revision "$r" -o none; then
          echo "Deactivated older revision $r (was at 0%)"
        else
          warn "Could not deactivate older revision $r; run: az containerapp revision deactivate -g $RG -n $APP --revision $r"; incomplete=1
        fi
      done 3<<<"$active"
    else
      warn "Could not list active revisions after the shift; deactivate every revision other than $new and $prev by hand."; incomplete=1
    fi
    if [ "$incomplete" = 1 ]; then
      warn "Shift done and verified ($new=100%), but older revisions may still be active (see above)."; exit 3
    fi
    echo "Active revisions now: $new (100%), $prev (0%, until retire)" ;;
  retire)
    prev="${2:-}"; new="${3:-}"; need_rev "$prev" "previous revision"; need_rev "$new" "new revision"
    [ "$new" != "$prev" ] || { echo "##vso[task.logissue type=error]new and previous revision are the same." >&2; exit 2; }
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 100 ] && [ "$pw" = 0 ] || err "Not retiring $prev: the split is new $new=$nw%, previous $prev=$pw% (want 100/0)."
    "$AZ" containerapp revision deactivate -g "$RG" -n "$APP" --revision "$prev" -o none \
      || err "Could not deactivate $prev; run: az containerapp revision deactivate -g $RG -n $APP --revision $prev"
    echo "Retired previous revision $prev (deactivated). Rollback now needs: az containerapp revision activate -g $RG -n $APP --revision $prev && $(rollback_cmd "$prev" "$new")" ;;
  abort)
    new="${2:-}"; prev="${3:-}"; need_rev "$new" "new revision"; need_rev "$prev" "previous revision"
    [ "$new" != "$prev" ] || { echo "##vso[task.logissue type=error]new and previous revision are the same." >&2; exit 2; }
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 0 ] && [ "$pw" = 100 ] || err "Not aborting: the split is new $new=$nw%, previous $prev=$pw% (abort is only for a hold at previous=100 / new=0)."
    if pinned_to "$(traffic_json)" "$new"; then
      "$AZ" containerapp revision label remove -g "$RG" -n "$APP" --label "$LABEL" -o none \
        || err "Could not remove label $LABEL from $new (traffic unchanged)."
    fi
    "$AZ" containerapp revision deactivate -g "$RG" -n "$APP" --revision "$new" -o none \
      || err "Could not deactivate $new (traffic unchanged, $prev keeps 100%)."
    echo "Hold aborted: $new deactivated, $prev keeps 100%" ;;
  *)
    echo "usage: api-revision-rollout.sh current | label <prev> | held | commit-of <rev> | shift <new> <prev> | retire <prev> <new> | abort <new> <prev>" >&2; exit 2 ;;
esac
