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
#   api-revision-rollout.sh drop-entry <prev> <new>
#                                          the ingress fallback (runbook "Fallback", rehearsal step 7),
#                                          only when `retire` can't deactivate <prev> because it still
#                                          has a traffic entry: with <new>=100 / <prev>=0, GET the app
#                                          with `az rest` at ACA_API_VERSION, assert the entry naming
#                                          <prev> (exactly one, weight 0, no label; the rest sum to 100,
#                                          else exit 1, no PATCH), check the GET has every ingress field
#                                          `az containerapp show` returns (H6), PATCH the ingress from
#                                          that GET minus that one entry, wait (capped) for Succeeded,
#                                          prove nothing else changed, then deactivate <prev>. Re-run
#                                          (Architect M1): entry already gone -> the checks that can
#                                          still run are repeated, and <prev> is deactivated only
#                                          with DROP_ENTRY_REVERIFIED=yes (per-run operator ack,
#                                          refused under TF_BUILD). Prints a no-parallel-changes
#                                          warning first (no If-Match between GET and PATCH).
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
# Architect H6 / Security P3-2: the ARM api-version of every `az rest` GET and PATCH (drop-entry) is
# the one the deploy Bicep uses for Microsoft.App/containerApps. `aspire deploy` generates that Bicep
# from Aspire.Hosting.Azure.AppContainers (Directory.Packages.props, 13.5.0), which writes
# `Microsoft.App/containerApps@2025-10-02-preview` in api-containerapp.module.bicep. Never `az
# containerapp show` for the GET: the CLI's own api-version can differ. A package bump must re-check
# this (scripts/tests/deploy-gates-yaml.test.sh pins both values).
ACA_API_VERSION=2025-10-02-preview
# Every provisioning wait is capped (N4 / P3-2): ROLLOUT_WAIT_TRIES polls, ROLLOUT_WAIT_SECONDS apart
# (default 60 x 5 s = 5 min); Failed or Canceled stops at once.
WAIT_TRIES="${ROLLOUT_WAIT_TRIES:-60}"; WAIT_SECONDS="${ROLLOUT_WAIT_SECONDS:-5}"
[[ "$WAIT_TRIES" =~ ^[1-9][0-9]{0,3}$ ]] && [[ "$WAIT_SECONDS" =~ ^[0-9]{1,3}$ ]] \
  || { echo "##vso[task.logissue type=error]ROLLOUT_WAIT_TRIES must be 1-9999 and ROLLOUT_WAIT_SECONDS 0-999." >&2; exit 2; }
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
wait_succeeded() { # <url> <when>: poll provisioningState (capped); stop on Failed/Canceled or at the cap
  local i=0 st
  while :; do
    st="$("$AZ" rest --method get --url "$1" --query properties.provisioningState -o tsv 2>/dev/null | tr -cd 'A-Za-z' || true)"
    case "$st" in
      Succeeded) return 0 ;;
      Failed|Canceled) err "$2: Container App $APP provisioningState is $st. Stopped; $3" ;;
    esac
    i=$((i+1))
    [ "$i" -lt "$WAIT_TRIES" ] || err "$2: Container App $APP provisioningState is still ${st:-unreadable} after $WAIT_TRIES checks ${WAIT_SECONDS}s apart (cap). Stopped; $3"
    sleep "$WAIT_SECONDS"
  done
}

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
      || err "Could not deactivate $prev; run: az containerapp revision deactivate -g $RG -n $APP --revision $prev. If Azure refuses because $prev still has a traffic entry, use the fallback (runbook; on prod only with Gonzalo's OK): AZURE_RESOURCE_GROUP=$RG scripts/deploy/api-revision-rollout.sh drop-entry $prev $new"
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
  drop-entry)
    prev="${2:-}"; new="${3:-}"; need_rev "$prev" "previous revision"; need_rev "$new" "new revision"
    [ "$new" != "$prev" ] || { echo "##vso[task.logissue type=error]new and previous revision are the same." >&2; exit 2; }
    nodeact="$prev was NOT deactivated and traffic is unchanged unless this message says the PATCH was sent."
    norerun="Do NOT re-run drop-entry blindly: check by hand (az containerapp ingress traffic show / hostname list -g $RG -n $APP) and decide the next step with the Architect."
    # Architect M1: a re-run that finds the entry already gone deactivates only with an explicit,
    # per-run operator ack. Read from this process's environment only; refused inside a pipeline
    # (TF_BUILD), where variable-group and pipeline variables become environment variables.
    reverified=0
    case "${DROP_ENTRY_REVERIFIED:-}" in
      "") ;;
      yes) [ -z "${TF_BUILD:-}" ] || { echo "##vso[task.logissue type=error]DROP_ENTRY_REVERIFIED is a per-run operator ack for a manual drop-entry; it is refused in a pipeline run (TF_BUILD set), where variables could set it." >&2; exit 2; }
           reverified=1 ;;
      *) echo "##vso[task.logissue type=error]DROP_ENTRY_REVERIFIED must be exactly 'yes' or unset." >&2; exit 2 ;;
    esac
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 100 ] && [ "$pw" = 0 ] || err "Not touching $prev: the split is new $new=$nw%, previous $prev=$pw% (want 100/0). $nodeact"
    id="$("$AZ" containerapp show -g "$RG" -n "$APP" --query id -o tsv 2>/dev/null | tr -d '\r' || true)"
    [[ "$id" =~ ^/subscriptions/[0-9a-fA-F-]{36}/resourceGroups/([A-Za-z0-9._()-]{1,90})/providers/Microsoft\.App/containerApps/api$ ]] \
      && [ "$(tr '[:upper:]' '[:lower:]' <<<"${BASH_REMATCH[1]}")" = "$(tr '[:upper:]' '[:lower:]' <<<"$RG")" ] \
      || err "Could not read the resource id of Container App $APP in $RG (or it is in another resource group). $nodeact"
    url="https://management.azure.com${id}?api-version=${ACA_API_VERSION}"
    # Security P3-2: the snapshots live in a private temp dir, removed on any exit. Secret values are
    # dropped before anything is written (names only), and no snapshot content is ever printed.
    tmp="$(mktemp -d)"; chmod 700 "$tmp"; trap 'rm -rf "$tmp"' EXIT
    names_only='.properties.configuration.secrets |= (if type == "array" then map({name: .name}) else . end)'
    get_app() { # <file>: the app at ACA_API_VERSION, secrets reduced to their names
      "$AZ" rest --method get --url "$url" -o json 2>/dev/null \
        | jq -S "$names_only" > "$tmp/$1" 2>/dev/null \
        && jq -e '.properties.configuration.ingress | type == "object"' "$tmp/$1" >/dev/null 2>&1 \
        || err "Could not read Container App $APP with az rest at api-version $ACA_API_VERSION (no ingress object). $nodeact"
    }
    snap() { # <prefix>: app, active revisions, hostname bindings
      get_app "$1.app.json"
      active_revisions | sort > "$tmp/$1.active" || err "Could not list the active revisions of $APP. $nodeact"
      "$AZ" containerapp hostname list -g "$RG" -n "$APP" -o json 2>/dev/null \
        | jq -S '[.[]? | {name, bindingType, certificateId}] | sort_by(.name)' > "$tmp/$1.hosts" 2>/dev/null \
        || err "Could not list the hostname bindings of $APP. $nodeact"
    }
    # Only the parts that must not change; secrets by name only (Reviewer: values never appear).
    rest_of() { jq -S '{configuration: (.properties.configuration | del(.ingress.traffic) | .secrets |= (if type == "array" then map({name: .name}) else . end)), template: .properties.template, latestRevisionName: .properties.latestRevisionName}' "$tmp/$1"; }
    traffic_minus() { jq -S --arg p "$prev" '[.properties.configuration.ingress.traffic[]? | select(.revisionName != $p)]' "$tmp/$1"; }
    entries_of() { jq --arg p "$prev" '[.properties.configuration.ingress.traffic[]? | select(.revisionName == $p)] | length' "$tmp/$1"; }
    crosscheck() { # <app file>: Architect H6 drift checks vs `az containerapp show` + hostname bindings
      "$AZ" containerapp show -g "$RG" -n "$APP" -o json 2>/dev/null | jq -S "$names_only" > "$tmp/show.json" 2>/dev/null && jq -e '.properties.configuration.ingress | type == "object"' "$tmp/show.json" >/dev/null 2>&1 \
        || err "Could not read Container App $APP with az containerapp show for the api-version check. $2"
      missing="$(jq -r --slurpfile g "$tmp/$1" '($g[0].properties.configuration.ingress) as $p | .properties.configuration.ingress | to_entries
          | map(select(.value != null and .value != [] and .value != {} and .value != "" and (.key as $k | $p | has($k) | not)) | .key) | join(" ")' "$tmp/show.json" | tr -cd 'A-Za-z0-9 ')"
      [ -z "$missing" ] || err "The GET at api-version $ACA_API_VERSION lacks ingress fields that az containerapp show returns: $missing. A PATCH at this version could drop them. $2"
      cmp -s <(jq -S "$doms" "$tmp/$1") <(jq -S "$doms" "$tmp/show.json") \
        || err "customDomains differ between the GET at api-version $ACA_API_VERSION and az containerapp show. $2"
      cmp -s <(jq -S '[.[].name] | sort' "$tmp/${1%.app.json}.hosts") <(jq -S "[$doms | .[].name] | sort" "$tmp/$1") \
        || err "The hostname bindings (az containerapp hostname list) are not the customDomains of the GET. $2"
    }
    doms='[.properties.configuration.ingress.customDomains // [] | .[] | {name, bindingType, certificateId}] | sort_by(.name)'
    proj="{secrets: ([.properties.configuration.secrets[]?.name] | sort), registries: ([.properties.configuration.registries[]? | {server, identity, passwordSecretRef}] | sort_by(.server)), activeRevisionsMode: .properties.configuration.activeRevisionsMode, customDomains: ($doms), containers: ([.properties.template.containers[]? | {name, image, env: ([.env[]? | {name, secretRef}] | sort_by(.name))}] | sort_by(.name)), latestRevisionName: .properties.latestRevisionName}"
    rest_is_100() { jq -e --arg p "$prev" '([.properties.configuration.ingress.traffic[]? | select(.revisionName != $p) | .weight // 0] | add // 0) == 100' "$tmp/$1" >/dev/null; }
    # Security P3-B: there is no If-Match/ETag between the GET and the PATCH.
    echo "WARNING: no other deploy, pipeline run or ingress/traffic edit on Container App $APP may run while drop-entry runs (the GET and the PATCH use no If-Match/ETag; a parallel change could be overwritten)." >&2
    wait_succeeded "$url" "Before the fallback" "$nodeact"
    snap before
    n="$(entries_of before.app.json)"
    if [ "$n" = 0 ]; then
      # Architect M1: the entry is already gone, so an earlier PATCH was applied, but this run did not
      # verify it (the PATCH may have errored or timed out after ARM applied it). Repeat every check
      # that can still be done, then deactivate only with DROP_ENTRY_REVERIFIED=yes.
      rest_is_100 before.app.json || err "No traffic entry names $prev, but the remaining weights do not sum to 100. $norerun $nodeact"
      jq -e --arg n "$new" '[.properties.configuration.ingress.traffic[]? | select(.revisionName == $n)] | length == 1 and .[0].weight == 100' "$tmp/before.app.json" >/dev/null \
        || err "No traffic entry names $prev, but $new is not on exactly one entry at weight 100. $norerun $nodeact"
      crosscheck before.app.json "$norerun $nodeact"
      # Reviewer (5847502466): the rest_of verify too. The pre-PATCH snapshot is gone, so compare the
      # same projection (secrets and env by name/secretRef only, registries, revision mode,
      # customDomains, containers, latestRevisionName) between the pinned GET and az containerapp show.
      cmp -s <(jq -S "$proj" "$tmp/before.app.json") <(jq -S "$proj" "$tmp/show.json") \
        || err "Re-run: the configuration/template projection (secret names, registries, revision mode, customDomains, containers, latestRevisionName) differs between the GET at api-version $ACA_API_VERSION and az containerapp show (values not printed). $norerun $nodeact"
      jq -e --arg n "$new" '.properties.latestRevisionName == $n' "$tmp/before.app.json" >/dev/null \
        || err "Re-run: latestRevisionName is not $new (a revision was created since). $norerun $nodeact"
      echo "Re-run: the traffic entry of $prev is already removed (an earlier PATCH was applied). Re-checked now: $prev gone, the rest sums to 100 with $new=100, ingress fields and customDomains match az containerapp show, hostname bindings = customDomains, configuration/template projection = az containerapp show, latestRevisionName = $new. The earlier PATCH's own before/after diff can NOT be repeated." >&2
        else
      # Assert (Architect H3 / Security P3-2): exactly one entry names $prev, weight 0, no label; the
      # rest sum to 100. Anything else exits 1 before the PATCH.
      jq -e --arg p "$prev" '[.properties.configuration.ingress.traffic[]? | select(.revisionName == $p)] as $e
          | ($e | length == 1) and ($e[0].weight // 0) == 0 and (($e[0].label // "") == "")' "$tmp/before.app.json" >/dev/null \
        && rest_is_100 before.app.json \
        || err "Assert failed: want exactly one traffic entry naming $prev at weight 0 with no label, and the other weights summing to 100 ($n entries name $prev). PATCH not sent. $nodeact"
      # Architect H6: the pinned GET must carry every ingress field the CLI's `az containerapp show`
      # returns (non-empty), the same customDomains, and bindings = customDomains; else no PATCH.
      crosscheck before.app.json "PATCH not sent. $nodeact"
      # PATCH body: the ingress object of the SAME GET with only that one entry filtered out.
      jq --arg p "$prev" '{properties: {configuration: {ingress: (.properties.configuration.ingress | .traffic |= map(select(.revisionName != $p)))}}}' "$tmp/before.app.json" > "$tmp/patch.json"
      echo "Removing the traffic entry of $prev (weight 0) with az rest PATCH at api-version $ACA_API_VERSION" >&2
      "$AZ" rest --method patch --url "$url" --body @"$tmp/patch.json" -o none 2>/dev/null \
        || err "The ingress PATCH returned an error; ARM may still have applied it. $prev was NOT deactivated. $norerun"
      wait_succeeded "$url" "After the PATCH" "the PATCH was sent; $prev was NOT deactivated. $norerun"
      snap after
      bad=""
      cmp -s <(rest_of before.app.json) <(rest_of after.app.json) || bad="$bad configuration-or-template-or-latestRevisionName"
      cmp -s "$tmp/before.active" "$tmp/after.active" || bad="$bad active-revisions"
      cmp -s "$tmp/before.hosts" "$tmp/after.hosts" || bad="$bad hostname-bindings"
      cmp -s <(traffic_minus before.app.json) <(jq -S '[.properties.configuration.ingress.traffic[]?]' "$tmp/after.app.json") || bad="$bad traffic"
      [ -z "$bad" ] || err "After the PATCH these changed (values not printed):$bad. Stopped (exit 1); $prev was NOT deactivated. $norerun"
      # Architect R2: the cross-version check again after the PATCH (customDomains via az containerapp show).
      crosscheck after.app.json "After the PATCH; $prev was NOT deactivated. $norerun"
      echo "customDomains before: $(jq -r "[$doms | .[].name] | join(\" \")" "$tmp/before.app.json" | tr -cd 'A-Za-z0-9. -' ) | after: $(jq -r "[$doms | .[].name] | join(\" \")" "$tmp/after.app.json" | tr -cd 'A-Za-z0-9. -')" >&2
      echo "PATCH verified: only the traffic entry of $prev was removed (configuration, template, latestRevisionName, active revisions and hostname bindings unchanged)" >&2
    fi
    if grep -qxF -- "$prev" "$tmp/before.active"; then
      if [ "$n" = 0 ] && [ "$reverified" != 1 ]; then
        err "Refusing to deactivate $prev on a re-run: this run did not send or verify the PATCH. Check by hand that only the traffic entry of $prev changed (customDomains, secrets by name, registries, template, bindings), decide with the Architect, then re-run with DROP_ENTRY_REVERIFIED=yes set for that one run (never in a variable group or pipeline). $prev was NOT deactivated."
      fi
      "$AZ" containerapp revision deactivate -g "$RG" -n "$APP" --revision "$prev" -o none \
        || err "Could not deactivate $prev after removing its traffic entry; run: az containerapp revision deactivate -g $RG -n $APP --revision $prev"
      ! active_revisions | grep -qxF -- "$prev" || err "$prev is still active after deactivate; check 'az containerapp revision list -g $RG -n $APP'."
      echo "Dropped the traffic entry of $prev and deactivated it ($new keeps 100%)"
    else
      echo "$prev has no traffic entry and is already inactive; nothing to do ($new keeps 100%)"
    fi ;;
  *)
    echo "usage: api-revision-rollout.sh current | label <prev> | held | commit-of <rev> | shift <new> <prev> | retire <prev> <new> | abort <new> <prev> | drop-entry <prev> <new>" >&2; exit 2 ;;
esac
