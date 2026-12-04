#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
target="${1:-$root/scripts/deploy/post-deploy-smoke.sh}"
matches="$(grep -nE 'printf[^#]*\|[[:space:]]*grep[[:space:]]+-q' "$target" || true)"
if [ -n "$matches" ]; then
  echo "smoke: use a here-string, grep -q ... <<<\"\$out\", instead of printf | grep -q. A pipe can kill the writer with SIGPIPE and skip the stop." >&2
  echo "$matches" >&2
  exit 1
fi
echo "smoke: all FAIL and WARNING stops read captured output without a pipe"
