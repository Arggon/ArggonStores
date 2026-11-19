#!/usr/bin/env bash
# Decide whether the current E2E attempt records Playwright traces.
#
# Tracing snapshots/screenshots/sources cost real time; the normal green CI run must not
# pay it. The first attempt of the `Run E2E tests` step prints 0 and leaves a marker; when
# the task retries after a failure (`retryCountOnTaskFailure: 1`), the marker exists and
# the retry prints 1, so a failing re-run still saves traces. A manual run can force it
# with the pipeline variable E2E_TRACE=1 (mapped to E2E_TRACE_REQUESTED).
#
# Usage: scripts/ci/e2e-trace-mode.sh MARKER_PATH
# Prints "1" (record traces) or "0" (do not).
set -euo pipefail

marker="${1:?usage: e2e-trace-mode.sh MARKER_PATH}"
requested="${E2E_TRACE_REQUESTED:-0}"
case "$requested" in
  1 | true | yes | TRUE | YES) echo 1; exit 0 ;;
esac

if [ -f "$marker" ]; then
  echo 1
  exit 0
fi

mkdir -p "$(dirname "$marker")"
: >"$marker"
echo 0
