#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
CHECK="$ROOT/scripts/ci/check-index-lf.sh"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

bash "$CHECK" >/dev/null || { echo "FAIL: repository has non-LF text files in index" >&2; exit 1; }

REPO="$TMP/repo"
mkdir -p "$REPO"
git -C "$REPO" init -q
git -C "$REPO" config user.email test@example.com
git -C "$REPO" config user.name test
git -C "$REPO" config core.autocrlf false

printf 'one\r\ntwo\r\n' > "$REPO/crlf.txt"
printf 'one\r\ntwo\n' > "$REPO/mixed.txt"
printf 'one\ntwo\n' > "$REPO/lf.txt"
printf '\x00\x01\r\n\x00' > "$REPO/binary.bin"
git -C "$REPO" add crlf.txt mixed.txt lf.txt binary.bin
git -C "$REPO" commit -qm seed

printf '* text=auto eol=crlf\n' > "$REPO/.gitattributes"
git -C "$REPO" add .gitattributes
git -C "$REPO" commit -qm add-gitattributes

out="$(bash "$CHECK" "$REPO" 2>&1)" && rc=0 || rc=$?
[ "$rc" -ne 0 ] || { echo "FAIL: CRLF/mixed-in-index text files accepted" >&2; exit 1; }
grep -q 'crlf.txt' <<<"$out" || { echo "FAIL: check did not name CRLF file" >&2; exit 1; }
grep -q 'mixed.txt' <<<"$out" || { echo "FAIL: check did not name mixed-EOL file" >&2; exit 1; }
grep -q 'git add --renormalize' <<<"$out" || { echo "FAIL: check did not name the fix" >&2; exit 1; }
! grep -q 'binary.bin' <<<"$out" || { echo "FAIL: binary file flagged as CRLF text" >&2; exit 1; }

git -C "$REPO" add --renormalize crlf.txt mixed.txt
git -C "$REPO" commit -qm renormalize
bash "$CHECK" "$REPO" >/dev/null || { echo "FAIL: LF-in-index repo with binary file rejected" >&2; exit 1; }

echo "index-lf: repo clean, planted CRLF/mixed rejected with named fix, renormalized LF and binary accepted"
