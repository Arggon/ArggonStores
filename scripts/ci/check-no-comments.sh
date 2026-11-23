#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"

if ! git rev-parse --verify -q HEAD^1 >/dev/null; then
  echo "check-no-comments: HEAD^1 is unavailable; use fetchDepth 2 or deeper." >&2
  exit 2
fi

exec python3 .githooks/no-comments.py --diff HEAD^1
