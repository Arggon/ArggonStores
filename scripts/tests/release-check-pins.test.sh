#!/usr/bin/env bash
# T-PARITY (ADDENDUM-2 section 5): every PINNED_*_SHA in scripts/deploy/run-release-prechecks.sh
# equals the sha256 of the repo file it gates, and each .sha256 pin is exactly one line naming its
# own path. A PLACEHOLDER constant (Data's revised file not landed yet) is reported as PENDING and
# must have no repo file yet; the wrapper fails closed (exit 2) on it.
#   scripts/tests/release-check-pins.test.sh [repo-root]
set -uo pipefail
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
W="$ROOT/scripts/deploy/run-release-prechecks.sh"
pass=0; fail=0; pending=0
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; }
const() { sed -n "s/^$1='\([^']*\)'.*/\1/p" "$W"; }
# name of the sha constant : the repo file it gates
for pair in CAR_SHA:scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql \
            SCAN_SHA:scripts/deploy/lib/dayc-scan.sh \
            VALIDATE_SHA:scripts/db/dayc/validate-prechecks.sql \
            D3_SHA:scripts/db/d3-owner-checks.sql \
            W3T_SHA:scripts/db/dayc/w3t-verify-1036.sql \
            D3_EXACT_SHA:scripts/db/dayc/d3-owner-checks.dayB-post.exact \
            D3_SHAPES_SHA:scripts/db/dayc/d3-owner-checks.dayB-post.shapes; do
  c="PINNED_${pair%%:*}"; f="${pair#*:}"; v="$(const "$c")"
  case "$v" in
    PLACEHOLDER-*)
      pending=$((pending+1))
      [ ! -e "$ROOT/$f" ] && ok "$c is a PLACEHOLDER (PENDING) and $f is not committed yet" || ko "$c is a PLACEHOLDER but $f exists"
      ;;
    *)
      [ -f "$ROOT/$f" ] && [ "$(sha256sum "$ROOT/$f" | cut -d' ' -f1)" = "$v" ] && ok "$c equals sha256($f)" || ko "$c != sha256($f)"
      ;;
  esac
done
for pin in scripts/db/dayc/*.sha256; do
  [ -e "$ROOT/$pin" ] || continue
  (cd "$ROOT" && [ "$(grep -c '' "$pin")" = 1 ] && grep -qxE "[0-9a-f]{64}  ${pin%.sha256}\.sql" "$pin" && sha256sum -c --status "$pin") \
    && ok "$pin is one line naming its own path and matches" || ko "$pin"
done
# The kit manifest line 96 sha for validate-prechecks.sql (2135 kit, not a draft).
[ "$(const PINNED_VALIDATE_SHA)" = d63c482adf0f049244658a29f9d95f7d1fbf34393d09cf6b71ffdcbe406c0d5e ] && ok "validate-prechecks.sql is the 2135 kit manifest line 96 file (d63c482a)" || ko "validate sha is not d63c482a"
echo "release-check-pins: $pass passed, $fail failed ($pending PENDING placeholder pins)"
[ "$fail" = 0 ]
