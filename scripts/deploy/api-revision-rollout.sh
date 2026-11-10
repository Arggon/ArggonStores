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
#                                          with DROP_ENTRY_REVERIFIED=<prev> plus run 1's kept
#                                          before-state (DROP_ENTRY_BEFORE/_SHA, diffed in full;
#                                          per-run operator inputs from a tty, refused under CI).
#                                          Run 1 keeps that file (mode 600, every value a salted
#                                          sha256, never a literal) before the PATCH in
#                                          DROP_ENTRY_KEEP_DIR (default ~/drop-entry-keep, mode 700;
#                                          refused inside a git work tree or under /workspace), and
#                                          deletes it once the PATCH is verified and <prev> is
#                                          inactive (its sha stays in the log). Prints a
#                                          no-parallel-changes warning first (no If-Match).
#
# Never disables ingress (that would drop customDomains). Every failure prints the restore command.
# Inputs: AZURE_RESOURCE_GROUP (required). AZ (default az) is a rehearsal-only seam (Architect M1):
# any other value is refused under a CI marker and unless AZURE_RESOURCE_GROUP is a rehearsal RG
# (rg-arggon-rehearsal-*); the harness stubs az on PATH instead. Values from Azure are validated before they reach the log or argv.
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
# Architect M1: a non-default AZ (rehearsal 7d's wrapper) never in CI and never outside a rehearsal RG.
if [ "$AZ" != az ]; then
  for m in TF_BUILD CI GITHUB_ACTIONS AGENT_ID BUILD_BUILDID SYSTEM_TEAMFOUNDATIONCOLLECTIONURI; do
    [ -z "${!m:-}" ] || { echo "##vso[task.logissue type=error]AZ is set to something other than az; refused because $m is set (the AZ seam is for the dev rehearsal only, never CI or a pipeline)." >&2; exit 2; }
  done
  [[ "$RG" =~ ^rg-arggon-rehearsal- ]] || { echo "##vso[task.logissue type=error]AZ is set to something other than az; refused because AZURE_RESOURCE_GROUP ($RG) is not a rehearsal resource group (rg-arggon-rehearsal-*)." >&2; exit 2; }
fi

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
    # Architect M1 / H-a / P-1: a re-run that finds the entry already gone but <prev> still active
    # deactivates only with a per-run operator ack bound to the revision (DROP_ENTRY_REVERIFIED=<prev>)
    # plus run 1's kept before-state (DROP_ENTRY_BEFORE=<file>, DROP_ENTRY_BEFORE_SHA=<sha256>). All
    # three are read from this process's environment only, refused under CI markers (TF_BUILD, CI,
    # GITHUB_ACTIONS, AGENT_ID, BUILD_BUILDID, SYSTEM_TEAMFOUNDATIONCOLLECTIONURI) and need a tty.
    # Security P3-D: refused under any CI/automation marker, and only from an interactive terminal
    # (stdin is a tty). There is no override: the harness gives the helper a real pty (script(1)).
    if [ -n "${DROP_ENTRY_REVERIFIED:-}${DROP_ENTRY_BEFORE:-}${DROP_ENTRY_BEFORE_SHA:-}" ]; then
      for v in TF_BUILD CI GITHUB_ACTIONS AGENT_ID BUILD_BUILDID SYSTEM_TEAMFOUNDATIONCOLLECTIONURI; do
        [ -z "${!v:-}" ] || { echo "##vso[task.logissue type=error]DROP_ENTRY_REVERIFIED / DROP_ENTRY_BEFORE / DROP_ENTRY_BEFORE_SHA are per-run operator inputs for a manual drop-entry; refused because $v is set (CI or pipeline run, where variables could set them)." >&2; exit 2; }
      done
      [ -t 0 ] || { echo "##vso[task.logissue type=error]DROP_ENTRY_REVERIFIED / DROP_ENTRY_BEFORE / DROP_ENTRY_BEFORE_SHA need an interactive terminal (stdin is not a tty); an automated wrapper can't pass the ack." >&2; exit 2; }
    fi
    reverified=0
    case "${DROP_ENTRY_REVERIFIED:-}" in
      "") ;;
      "$prev") reverified=1 ;;
      *) echo "##vso[task.logissue type=error]DROP_ENTRY_REVERIFIED must be exactly the previous revision name ($prev) or unset; 'yes' or another revision is refused." >&2; exit 2 ;;
    esac
    before_file="${DROP_ENTRY_BEFORE:-}"; before_sha="${DROP_ENTRY_BEFORE_SHA:-}"
    [ -z "$before_sha" ] || [[ "$before_sha" =~ ^[0-9a-f]{64}$ ]] \
      || { echo "##vso[task.logissue type=error]DROP_ENTRY_BEFORE_SHA must be the 64-hex sha256 drop-entry printed in run 1." >&2; exit 2; }
    nw="$(weight_of "$new")"; pw="$(weight_of "$prev")"
    [ "$nw" = 100 ] && [ "$pw" = 0 ] || err "Not touching $prev: the split is new $new=$nw%, previous $prev=$pw% (want 100/0). $nodeact"
    id="$("$AZ" containerapp show -g "$RG" -n "$APP" --query id -o tsv 2>/dev/null | tr -d '\r' || true)"
    [[ "$id" =~ ^/subscriptions/([0-9a-fA-F-]{36})/resourceGroups/([A-Za-z0-9._()-]{1,90})/providers/Microsoft\.App/containerApps/api$ ]] \
      && [ "$(tr '[:upper:]' '[:lower:]' <<<"${BASH_REMATCH[2]}")" = "$(tr '[:upper:]' '[:lower:]' <<<"$RG")" ] \
      || err "Could not read the resource id of Container App $APP in $RG (or it is in another resource group). $nodeact"
    # Architect H4 / Security P3-1: the kept before-state is bound to this target (header, checked on re-run).
    sub="$(tr '[:upper:]' '[:lower:]' <<<"${BASH_REMATCH[1]}")"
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
    # Architect P-1 / Security P2-1: run 1's before-state: rest_of (configuration minus traffic, so
    # every ingress field; template; latestRevisionName), the traffic list minus <prev> (labels
    # included), hostname bindings, active revisions. Every scalar leaf is replaced by
    # "sha256:<hex>" of the run's salt + its JSON encoding, so the file holds no literal value (env
    # values, probe headers, scale-rule metadata, ...) yet a leaf-by-leaf diff still names the field.
    # The header (schema, prev, new, apiVersion, subscription, resourceGroup, appId, salt) stays plain.
    hash_leaves() { # <in.json> <out.json>: every scalar leaf -> sha256 of "$salt\n<its JSON>"
      local line h
      jq -r 'paths(scalars) as $p | ($p | tojson) + "\t" + (getpath($p) | tojson)' "$1" > "$1.leaves" || return 1
      while IFS= read -r line; do
        h="$(printf '%s\n%s' "$salt" "${line#*$'\t'}" | sha256sum)"; printf '%s\t%s\n' "${line%%$'\t'*}" "${h%% *}"
      done < "$1.leaves" > "$1.hashed" || return 1
      jq -S -n -R --slurpfile d "$1" 'reduce (inputs | split("\t")) as [$p, $h] ($d[0]; setpath($p | fromjson; "sha256:" + $h))' < "$1.hashed" > "$2"
    }
    state_of() { # <prefix> <traffic: minus|all> <out file>
      # Security P3-3: the plain parts go through files in the private $tmp, never jq's argv (ps).
      if [ "$2" = minus ]; then traffic_minus "$1.app.json" > "$tmp/st.traffic"; else jq -S '[.properties.configuration.ingress.traffic[]?]' "$tmp/$1.app.json" > "$tmp/st.traffic"; fi \
        && rest_of "$1.app.json" > "$tmp/st.rest" && jq -R . "$tmp/$1.active" | jq -s . > "$tmp/st.active" && printf '%s' "$salt" > "$tmp/st.salt" \
        && jq -n -S --slurpfile rest "$tmp/st.rest" --slurpfile traffic "$tmp/st.traffic" --slurpfile hosts "$tmp/$1.hosts" --slurpfile active "$tmp/st.active" \
          '{rest_of: $rest[0], traffic: $traffic[0], hosts: $hosts[0], active: $active[0]}' > "$tmp/state.plain" \
        && hash_leaves "$tmp/state.plain" "$tmp/state.hashed" \
        && jq -S --arg p "$prev" --arg n "$new" --arg v "$ACA_API_VERSION" --arg s "$sub" --arg g "$RG" --arg i "$id" --rawfile salt "$tmp/st.salt" \
          '{schema: 2, prev: $p, new: $n, apiVersion: $v, subscription: $s, resourceGroup: $g, appId: $i, salt: $salt} + .' "$tmp/state.hashed" > "$3" \
        && rm -f "$tmp/state.plain" "$tmp/state.plain.leaves" "$tmp/state.plain.hashed" "$tmp/state.hashed" "$tmp"/st.*
    }
    diff_paths() { # <a.json> <b.json>: ALL differing leaf paths (names and indexes only, never values)
      jq -n -r --slurpfile a "$1" --slurpfile b "$2" '$a[0] as $x | $b[0] as $y
        | ([$x, $y] | map([paths((type != "object" and type != "array") or length == 0)]) | add | unique)
        | map(. as $q | select(($x | try getpath($q) catch "<absent>") != ($y | try getpath($q) catch "<absent>")))
        | map(map(tostring) | join(".")) | .[]' | tr -cd 'A-Za-z0-9._\n-'
    }
    first40() { # <lines>: the first 40, then "+N more"; counted first, no pipe a SIGPIPE could stop (Security P3-3)
      local all="$1" c
      [ -n "$all" ] || return 0
      c="$(grep -c '' <<<"$all")"
      head -n 40 <<<"$all" | tr '\n' ' '
      [ "$c" -le 40 ] || printf '+%s more' "$((c - 40))"
    }
    rest_is_100() { jq -e --arg p "$prev" '([.properties.configuration.ingress.traffic[]? | select(.revisionName != $p) | .weight // 0] | add // 0) == 100' "$tmp/$1" >/dev/null; }
    # Security P3-B: there is no If-Match/ETag between the GET and the PATCH.
    echo "WARNING: no other deploy, pipeline run or ingress/traffic edit on Container App $APP may run while drop-entry runs (the GET and the PATCH use no If-Match/ETag; a parallel change could be overwritten)." >&2
    wait_succeeded "$url" "Before the fallback" "$nodeact"
    snap before
    kept=""; kept_sha=""; salt=""
    n="$(entries_of before.app.json)"
    if [ "$n" = 0 ]; then
      # Architect M1: the entry is already gone, so an earlier PATCH was applied, but this run did not
      # verify it (the PATCH may have errored or timed out after ARM applied it). Repeat every check
      # that can still be done, then deactivate only with DROP_ENTRY_REVERIFIED=<prev> and run 1's kept
      # before-state (DROP_ENTRY_BEFORE/_SHA), diffed in full (Architect P-1 / Security P3-C).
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
      echo "Re-run: the traffic entry of $prev is already removed (an earlier PATCH was applied). Re-checked now: $prev gone, the rest sums to 100 with $new=100, ingress fields and customDomains match az containerapp show, hostname bindings = customDomains, configuration/template projection = az containerapp show, latestRevisionName = $new. The earlier PATCH's own before/after diff can NOT be repeated here; run 1's kept before-state (DROP_ENTRY_BEFORE) is diffed below before any deactivate." >&2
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
      # Architect P-1: keep run 1's before-state outside the temp dir (mode 600 in a 700 dir), before
      # the PATCH, so a re-run after an errored/timed-out PATCH can diff against it.
      # Where run 1 keeps it: never the trap-cleaned temp dir, never a repo checkout by default.
      keep_dir="${DROP_ENTRY_KEEP_DIR:-${HOME:-}/drop-entry-keep}"
      [ "$keep_dir" != /drop-entry-keep ] || err "Set HOME or DROP_ENTRY_KEEP_DIR for the before-state file. PATCH not sent. $nodeact"
      ( umask 077; mkdir -p "$keep_dir" ) && [ -d "$keep_dir" ] && [ ! -L "$keep_dir" ] && [ "$(stat -c %a "$keep_dir")" = 700 ] && [ "$(stat -c %u "$keep_dir")" = "$(id -u)" ] \
        || err "The keep dir for the before-state ($keep_dir, DROP_ENTRY_KEEP_DIR) must be a directory you own with mode 700. PATCH not sent. $nodeact"
      # Architect H2 / Security P3-2: never where an artifact upload or `git add` could pick it up.
      keep_real="$(realpath -e -- "$keep_dir" 2>/dev/null || true)"
      [ -n "$keep_real" ] || err "Could not resolve the keep dir $keep_dir. PATCH not sent. $nodeact"
      case "$keep_real/" in /workspace/*) err "The keep dir for the before-state ($keep_dir -> $keep_real) is under /workspace; use one outside any checkout or workspace (default ~/drop-entry-keep). PATCH not sent. $nodeact" ;; esac
      # Architect M2 / Security P3-1 (fail closed): (a) no ancestor (keep dir included) is named .git or
      # holds a .git entry, without asking git; (b) git, with no env that limits discovery, finds no
      # repository (work tree, inside .git, bare); any git error other than "not a git repository" refuses.
      ingit="The keep dir for the before-state ($keep_dir -> $keep_real) is inside a git repository (work tree, .git or bare repo); use one outside any checkout (default ~/drop-entry-keep). PATCH not sent. $nodeact"
      d=""; IFS=/ read -r -a parts <<<"${keep_real#/}"
      [ ! -e /.git ] || err "$ingit"
      for part in "${parts[@]}"; do d="$d/$part"; [ "$part" != .git ] && [ ! -e "$d/.git" ] || err "$ingit"; done
      command -v git >/dev/null || err "git is needed to check that the keep dir $keep_dir is not inside a git repository. PATCH not sent. $nodeact"
      git_rc=0; env -u GIT_DIR -u GIT_WORK_TREE -u GIT_COMMON_DIR -u GIT_CEILING_DIRECTORIES -u GIT_DISCOVERY_ACROSS_FILESYSTEM \
        git -C "$keep_real" rev-parse --git-dir >/dev/null 2>"$tmp/git.err" || git_rc=$?
      [ "$git_rc" != 0 ] || err "$ingit"
      grep -q 'not a git repository' "$tmp/git.err" \
        || err "git could not tell whether the keep dir $keep_dir ($keep_real) is inside a git repository (git exit $git_rc); refused (fail closed). PATCH not sent. $nodeact"
      # Security P3-4: the printed DROP_ENTRY_BEFORE is absolute even for a relative DROP_ENTRY_KEEP_DIR.
      kept="$keep_real/drop-entry-$prev-$(date -u +%Y%m%dT%H%M%SZ)-$$.json"
      [ ! -e "$kept" ] && [ ! -L "$kept" ] || err "$kept already exists. PATCH not sent. $nodeact"
      salt="$(head -c 32 /dev/urandom | sha256sum | cut -c1-64)"
      [[ "$salt" =~ ^[0-9a-f]{64}$ ]] || err "Could not make a salt for the before-state. PATCH not sent. $nodeact"
      state_of before minus "$tmp/kept.json" || err "Could not build the before-state. PATCH not sent. $nodeact"
      kept_sha="$(sha256sum "$tmp/kept.json" | cut -d' ' -f1)"
      # Reviewer nit: exclusive create (noclobber: O_EXCL, a planted file or symlink makes it fail),
      # 600 from creation (umask 077), then the written file must hash to what was printed.
      ( umask 077; set -C; cat "$tmp/kept.json" > "$kept" ) 2>/dev/null && [ -f "$kept" ] && [ ! -L "$kept" ] && chmod 600 "$kept" \
        && [ "$(sha256sum "$kept" | cut -d' ' -f1)" = "$kept_sha" ] \
        || err "Could not create the before-state file $kept exclusively. PATCH not sent. $nodeact"
      echo "Before-state kept (no literal values, every value hashed; content not printed): DROP_ENTRY_BEFORE=$kept DROP_ENTRY_BEFORE_SHA=$kept_sha. Share only this path and sha256 (and any STOP field names) with the Architect, never the file." >&2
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
    # Architect H3 / Security P2-1: once the PATCH is verified (this run, or the acked re-run's diff)
    # and <prev> is inactive, the before-state is no longer needed: delete it, print its sha for the
    # decision record.
    drop_kept() {
      [ -n "$kept" ] || return 0
      if rm -f -- "$kept" && [ ! -e "$kept" ]; then
        echo "Before-state deleted ($prev inactive, PATCH verified): $kept. Record DROP_ENTRY_BEFORE_SHA=$kept_sha in the decision." >&2
      else
        warn "Could not delete the before-state $kept; delete it by hand (rm -- '$kept') and record DROP_ENTRY_BEFORE_SHA=$kept_sha in the decision."
      fi
    }
    if grep -qxF -- "$prev" "$tmp/before.active"; then
      if [ "$n" = 0 ]; then
        # Reviewer nit (5847913507): name the out-of-band baselines, not just the live show (which
        # would also be empty if the PATCH had dropped a binding).
        refuse_rerun() { err "Refusing to deactivate $prev on a re-run: $*. $prev was NOT deactivated. Check by hand against baselines from BEFORE the PATCH, not only the live az containerapp show: (1) run 1's kept before-state file ${before_file:-(the DROP_ENTRY_BEFORE=<path> run 1 printed, under ${DROP_ENTRY_KEEP_DIR:-~/drop-entry-keep})} and its sha256; (2) the hold / Day C 'az containerapp hostname list -g $RG -n $APP' output in that run's log (prod: api.arggonstores.com) vs the hostname list now. Keep run 1's output and its before-state file; share only the path and sha256 (and any STOP field names) when asking the Architect, never the file; record the decision, then re-run with DROP_ENTRY_REVERIFIED=$prev DROP_ENTRY_BEFORE=<run 1 file> DROP_ENTRY_BEFORE_SHA=<run 1 sha256> set for that one run only (never in a variable group, pipeline or file)."; }
        [ "$reverified" = 1 ] || refuse_rerun "this run did not send or verify the PATCH (no DROP_ENTRY_REVERIFIED=$prev)"
        [ -n "$before_file" ] && [ -n "$before_sha" ] || refuse_rerun "DROP_ENTRY_BEFORE and DROP_ENTRY_BEFORE_SHA (run 1's kept before-state) are both required"
        [ -f "$before_file" ] && [ ! -L "$before_file" ] && [ -r "$before_file" ] || refuse_rerun "DROP_ENTRY_BEFORE is not a readable regular file"
        [ "$(stat -c %a "$before_file")" = 600 ] && [ "$(stat -c %u "$before_file")" = "$(id -u)" ] || refuse_rerun "DROP_ENTRY_BEFORE must be mode 600 and owned by you"
        # Reviewer nit: hash exactly what is verified: a private copy, read from here on.
        cp -- "$before_file" "$tmp/kept.copy" 2>/dev/null || refuse_rerun "DROP_ENTRY_BEFORE could not be copied for the check"
        [ "$(sha256sum "$tmp/kept.copy" | cut -d' ' -f1)" = "$before_sha" ] || refuse_rerun "the sha256 of DROP_ENTRY_BEFORE does not match DROP_ENTRY_BEFORE_SHA (file changed or wrong file)"
        jq -e --arg p "$prev" --arg n "$new" --arg v "$ACA_API_VERSION" '.schema == 2 and .prev == $p and .new == $n and .apiVersion == $v' "$tmp/kept.copy" >/dev/null 2>&1 \
          || refuse_rerun "DROP_ENTRY_BEFORE is not a drop-entry before-state for $prev / $new at api-version $ACA_API_VERSION (schema 2)"
        jq -e --arg s "$sub" --arg g "$RG" --arg i "$id" '(.subscription | ascii_downcase) == $s and (.resourceGroup | ascii_downcase) == ($g | ascii_downcase) and (.appId | ascii_downcase) == ($i | ascii_downcase)' "$tmp/kept.copy" >/dev/null 2>&1 \
          || refuse_rerun "DROP_ENTRY_BEFORE was kept for another target (its subscription / resource group / app id are not $sub / $RG / $id)"
        salt="$(jq -r '.salt' "$tmp/kept.copy" 2>/dev/null || true)"
        [[ "$salt" =~ ^[0-9a-f]{64}$ ]] || refuse_rerun "DROP_ENTRY_BEFORE has no valid salt"
        state_of before all "$tmp/now.state" || err "Could not build the current state for the diff. $prev was NOT deactivated. $norerun"
        jq -S 'del(.schema, .prev, .new, .apiVersion, .subscription, .resourceGroup, .appId, .salt)' "$tmp/kept.copy" > "$tmp/kept.state"
        jq -S 'del(.schema, .prev, .new, .apiVersion, .subscription, .resourceGroup, .appId, .salt)' "$tmp/now.state" > "$tmp/now2.state"
        changed="$(diff_paths "$tmp/kept.state" "$tmp/now2.state")" || err "Could not diff against run 1's before-state. $prev was NOT deactivated. $norerun"
        [ -z "$changed" ] || err "STOP: the app differs from run 1's before-state in (field names only, values not printed): $(first40 "$changed"). $prev was NOT deactivated. $norerun"
        echo "Re-run: run 1's before-state verified (sha256 ok, same subscription / resource group / app id); configuration incl. full ingress values, template, latestRevisionName, traffic with labels, hostname bindings and active revisions unchanged apart from the removed entry. Ack DROP_ENTRY_REVERIFIED=$prev." >&2
        kept="$before_file"; kept_sha="$before_sha"
      fi
      "$AZ" containerapp revision deactivate -g "$RG" -n "$APP" --revision "$prev" -o none \
        || err "Could not deactivate $prev after removing its traffic entry; run: az containerapp revision deactivate -g $RG -n $APP --revision $prev"
      ! active_revisions | grep -qxF -- "$prev" || err "$prev is still active after deactivate; check 'az containerapp revision list -g $RG -n $APP'."
      echo "Dropped the traffic entry of $prev and deactivated it ($new keeps 100%)"
      drop_kept
    else
      if [ "$n" = 0 ]; then
        # Security P3-4: nothing is deactivated here, so no kept file is touched; say where it goes.
        echo "$prev has no traffic entry and is already inactive; nothing to do ($new keeps 100%). Any before-state run 1 kept is left as it is: delete it with the after-bake cleanup (rm -f -- ${DROP_ENTRY_KEEP_DIR:-~/drop-entry-keep}/drop-entry-$prev-*.json) and record its sha256."
      else
        echo "$prev has no traffic entry and is already inactive; nothing to do ($new keeps 100%)"
        drop_kept
      fi
    fi ;;
  *)
    echo "usage: api-revision-rollout.sh current | label <prev> | held | commit-of <rev> | shift <new> <prev> | retire <prev> <new> | abort <new> <prev> | drop-entry <prev> <new>" >&2; exit 2 ;;
esac
