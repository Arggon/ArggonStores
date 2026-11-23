#!/usr/bin/env bash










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
