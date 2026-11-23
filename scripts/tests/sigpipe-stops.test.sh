#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

bash "$ROOT/scripts/ci/check-sigpipe-stops.sh" || { echo "FAIL: current release prechecks script has a pipe-to-grep stop" >&2; exit 1; }

cp "$ROOT/scripts/deploy/run-release-prechecks.sh" "$TMP/broken.sh"
printf 'if printf "%%s\\n" "$out" | grep -qE "NOTICE:.*FAIL "; then exit 1; fi\n' >> "$TMP/broken.sh"
out="$(bash "$ROOT/scripts/ci/check-sigpipe-stops.sh" "$TMP/broken.sh" 2>&1)" && rc=0 || rc=$?
[ "$rc" -ne 0 ] || { echo "FAIL: past pipe-to-grep stop accepted" >&2; exit 1; }
grep -q 'here-string' <<<"$out" || { echo "FAIL: lint did not name the fix" >&2; exit 1; }

echo "sigpipe stops: current script clean, past pipe-to-grep stop rejected with named fix"
