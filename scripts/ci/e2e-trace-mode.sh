#!/usr/bin/env bash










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
