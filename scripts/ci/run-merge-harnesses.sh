#!/usr/bin/env bash

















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
    "./scripts/tests/no-comments-hook.test.sh"
    "./scripts/tests/no-comments-diff.test.sh"
    "./scripts/tests/index-lf.test.sh"
    "./scripts/tests/webhook-replay.test.sh"
    "./scripts/tests/sale-void-stock.test.sh"
    "./scripts/tests/sigpipe-stops.test.sh"
    "./scripts/tests/classify-changes.test.sh"
    "./scripts/tests/playwright-chromium-ready.test.sh"
    "./scripts/tests/ci-local-workflow.test.sh"
    "./scripts/tests/canonical-host.test.sh"
    "./scripts/tests/release-images-workflow.test.sh"
    "./scripts/tests/third-party-notices.test.sh"
    "./scripts/tests/production-stack.test.sh"
    "./scripts/tests/stack-scripts.test.sh"
    "./scripts/tests/deploy-workflow.test.sh"
    "./scripts/tests/local-ci-entrypoint.test.sh"


    "./scripts/tests/release-check-pins.test.sh"
    "./scripts/tests/deploy-gates-yaml.test.sh"
    "./scripts/tests/post-deploy-smoke.test.sh"
    "./scripts/tests/wait-for-load.test.sh"
    "./scripts/tests/cleanup-testcontainers.test.sh"
    "./scripts/tests/e2e-trace-mode.test.sh"
    "./scripts/tests/coverage-trx-publish.test.sh"
    "./scripts/tests/coverage-gate.test.sh"
    "./scripts/tests/merge-harness-runner.test.sh"
    "./scripts/tests/test-with-trx-guard.test.sh"
    "./scripts/tests/deploy-settings.test.sh"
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
