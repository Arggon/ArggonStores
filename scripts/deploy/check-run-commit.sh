#!/usr/bin/env bash
# Commit guard for every prod run (Security P3-1; was labeled/cutover only, Architect H4 / Security N2).
# Prints this run's commit on stdout when the checkout HEAD is exactly the commit the run says it
# builds; otherwise exits 1 before anything changes. Read-only: git and the environment only, no az.
#   - Azure Pipelines (TF_BUILD set): BUILD_SOURCEVERSION is required (empty fails closed, no
#     fallback to HEAD) and must be a full 40-character sha.
#   - Elsewhere: BUILD_SOURCEVERSION if set, else the checkout HEAD.
#   - The checkout HEAD (git rev-parse HEAD) must be readable and equal to it. An empty or failing
#     rev-parse fails closed.
# Called by the pipeline's first deploy step (runCommit, every prod run including migrateOnly) and
# by deploy-prod.sh (prod runs and every labeled/cutover run).
set -euo pipefail
set +x
fail() { echo "##vso[task.logissue type=error]$* Nothing changed." >&2; exit 1; }
if [ -n "${TF_BUILD:-}" ]; then
  run_commit="${BUILD_SOURCEVERSION:-}"
  [ -n "$run_commit" ] || fail "Could not read this run's commit: BUILD_SOURCEVERSION is empty in an Azure Pipelines run (TF_BUILD set)."
else
  run_commit="${BUILD_SOURCEVERSION:-$(git rev-parse HEAD 2>/dev/null || true)}"
fi
[[ "$run_commit" =~ ^[0-9a-f]{40}$ ]] || fail "Could not read this run's commit (BUILD_SOURCEVERSION / git HEAD is not a full sha); a prod, labeled or cutover run needs it."
checkout_head="$(git rev-parse HEAD 2>/dev/null || true)"
[[ "$checkout_head" =~ ^[0-9a-f]{40}$ ]] || fail "Could not read the checkout's HEAD commit (git rev-parse HEAD failed or returned nothing); a prod, labeled or cutover run needs it to match BUILD_SOURCEVERSION ($run_commit)."
[ "$checkout_head" = "$run_commit" ] || fail "The checkout ($checkout_head) is not BUILD_SOURCEVERSION ($run_commit)."
echo "Run commit check passed: checkout HEAD = BUILD_SOURCEVERSION = $run_commit" >&2
printf '%s\n' "$run_commit"
