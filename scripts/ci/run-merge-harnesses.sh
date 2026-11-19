#!/usr/bin/env bash
# Run the merge-pr-harness battery in parallel.
#
# The `merge-pr-harness` job used to run ~22 hermetic checks one after another
# (~2 min wall on the single self-hosted agent, task-ci-run-the-merge-harness-battery-in-parallel).
# They touch only temp dirs / read the repo, so bounded parallelism is safe and cuts
# the job to roughly the slowest few checks.
#
# Usage: scripts/ci/run-merge-harnesses.sh [COMMAND...]
#   No args: the built-in battery (the YAML job calls it this way).
#   Args:   runs exactly those shell commands (used by the harness; each arg is a
#           command string, run through `bash -c` from the repo root).
#
# Env: MERGE_HARNESS_JOBS (default 4) - max concurrent commands.
#
# Output: one `ok`/`FAIL` line per command with its duration; on failure the full log
# is printed. Exit 0 only when every command exits 0. Each command's output is kept
# in its own temp log, so interleaving cannot corrupt another check's assertions.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
jobs="${MERGE_HARNESS_JOBS:-4}"
case "$jobs" in
  '' | *[!0-9]* | 0) jobs=4 ;;
esac

if [ "$#" -gt 0 ]; then
  entries=("$@")
else
  entries=(
    "./scripts/tests/merge-pr.test.sh"
    "./scripts/tests/reuse-pr-result.test.sh"
    "./scripts/tests/classify-changes.test.sh"
    "./scripts/tests/playwright-chromium-ready.test.sh"
    "./scripts/tests/ci-agent-scripts.test.sh"
    "./scripts/tests/ci-diff-step.test.sh"
    "./scripts/tests/apply-migrations.test.sh"
    "./scripts/tests/check-table-owners.test.sh"
    # The release-prechecks suite (393 assertions, 78 s serial) runs as five balanced
    # groups: SHARD=n/SHARD_TOTAL=5 (task-ci-shard-the-release-prechecks-harness).
    "SHARD=1 SHARD_TOTAL=5 ./scripts/tests/run-release-prechecks.test.sh"
    "SHARD=2 SHARD_TOTAL=5 ./scripts/tests/run-release-prechecks.test.sh"
    "SHARD=3 SHARD_TOTAL=5 ./scripts/tests/run-release-prechecks.test.sh"
    "SHARD=4 SHARD_TOTAL=5 ./scripts/tests/run-release-prechecks.test.sh"
    "SHARD=5 SHARD_TOTAL=5 ./scripts/tests/run-release-prechecks.test.sh"
    "./scripts/tests/dayc-scan-parity.test.sh"
    "./scripts/tests/release-check-pins.test.sh"
    "./scripts/tests/deploy-gates-yaml.test.sh"
    "./scripts/tests/deploy-env-guard.test.sh"
    "./scripts/tests/post-deploy-smoke.test.sh"
    "./scripts/tests/api-revision-rollout.test.sh"
    "./scripts/tests/wait-for-load.test.sh"
    "./scripts/tests/pipeline-agent-demands.test.sh"
    "./scripts/tests/cleanup-testcontainers.test.sh"
    "./scripts/tests/e2e-trace-mode.test.sh"
    "./scripts/tests/merge-harness-runner.test.sh"
    "./scripts/tests/run-host-network-image.test.sh"
    "./scripts/tests/dotnet-heavy-shim.test.sh"
    # The two bicep checks share one pinned CLI download dir, so they run serially
    # in ONE slot instead of racing each other.
    "./scripts/ci/bicep-build-email.sh && ./scripts/ci/bicep-build-postgres-chile.sh"
  )
fi

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

declare -A idx_of=()
results=()
started=()
finished=()
declare -A finished_at=()
running=0
for i in "${!entries[@]}"; do
  started[$i]=$SECONDS
  ( cd "$root" && bash -c "${entries[$i]}" ) >"$tmp/$i.log" 2>&1 &
  pid=$!
  idx_of[$pid]=$i
  running=$((running + 1))
  if [ "$running" -ge "$jobs" ]; then
    rc=0
    wait -n -p done_pid || rc=$?
    finished="${idx_of[$done_pid]:-}"
    if [ -n "$finished" ]; then
      results[$finished]=$rc
      finished_at[$finished]=$SECONDS
      unset "idx_of[$done_pid]"
      running=$((running - 1))
    fi
  fi
done
for pid in "${!idx_of[@]}"; do
  rc=0
  wait "$pid" || rc=$?
  results[${idx_of[$pid]}]=$rc
  finished_at[${idx_of[$pid]}]=$SECONDS
done

label_of() {
  local cmd="$1"
  case "$cmd" in
    *"&&"*) echo "bicep build/lint (email + postgres-chile)" ;;
    *SHARD_TOTAL=*) echo "run-release-prechecks (shard $(sed -n 's/^SHARD=\([0-9]*\).*/\1/p' <<<"$cmd")/5)" ;;
    *) basename "$cmd" ;;
  esac
}

failed=0
for i in "${!entries[@]}"; do
  rc="${results[$i]:-1}"
  took=$(( ${finished_at[$i]:-$SECONDS} - ${started[$i]:-$SECONDS} ))
  if [ "$rc" -eq 0 ]; then
    echo "ok   $(label_of "${entries[$i]}") (${took}s)"
  else
    failed=$((failed + 1))
    echo "FAIL $(label_of "${entries[$i]}") (${took}s, exit $rc)"
    echo "----- ${entries[$i]} output -----"
    cat "$tmp/$i.log"
    echo "----- end ${entries[$i]} -----"
  fi
done

echo
echo "merge-harness battery: $(( ${#entries[@]} - failed ))/${#entries[@]} passed, $failed failed (jobs=$jobs)"
[ "$failed" -eq 0 ]
