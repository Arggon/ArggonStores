#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
repo="${1:-$root}"

eol_out="$(git -C "$repo" ls-files --eol)"
bad="$(grep -E '^i/(crlf|mixed)[[:space:]]' <<<"$eol_out" || true)"
if [ -n "$bad" ]; then
  echo "check-index-lf: tracked text files must use LF in the git index (i/lf); run 'git add --renormalize <path>' on:" >&2
  printf '%s\n' "$bad" >&2
  exit 1
fi
echo "check-index-lf: all tracked text files use LF in the git index"
