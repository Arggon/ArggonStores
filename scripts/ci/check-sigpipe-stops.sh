#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
target="${1:-$root/scripts/deploy/run-release-prechecks.sh}"
matches="$(grep -nE 'printf[^#]*\|[[:space:]]*grep[[:space:]]+-q' "$target" || true)"
if [ -n "$matches" ]; then
  echo "release-prechecks: use a here-string, grep -q ... <<<\"\$out\", instead of printf | grep -q. A pipe can kill the writer with SIGPIPE and skip the stop." >&2
  echo "$matches" >&2
  exit 1
fi
echo "release-prechecks: all FAIL and WARNING stops read captured output without a pipe"
