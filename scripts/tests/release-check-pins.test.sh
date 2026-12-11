#!/usr/bin/env bash
set -uo pipefail

ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
pass=0; fail=0
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; }

for pair in \
  d55822f3edae352cb8ad72581d57c2d1c7d180c5985c078940ee93eb15e72d98:scripts/db/grant-assertions.sql \
  1cee92df57d1a789cc615c00a9fdda8dac69d8c45a4213e7f7043f74c03ffcd9:scripts/db/d3-owner-checks.sql; do
  want="${pair%%:*}"; f="${pair#*:}"; pin="${f%.sql}.sha256"
  [ -f "$ROOT/$f" ] && ok "$f exists" || ko "$f is missing"
  [ "$(sha256sum "$ROOT/$f" | cut -d' ' -f1)" = "$want" ] \
    && ok "sha256($f) equals the pinned $want" || ko "sha256($f) drifted from $want"
  (cd "$ROOT" && [ "$(grep -c '' "$pin")" = 1 ] && grep -qxE "[0-9a-f]{64}  $f" "$pin" && sha256sum -c --status "$pin") \
    && ok "$pin is one line naming its own path and matches" || ko "$pin"
done

[ -e "$ROOT/scripts/db/release-prechecks.sql" ] || [ -e "$ROOT/scripts/db/release-postchecks.sql" ] || [ -e "$ROOT/scripts/db/dayc" ] \
  && ko "the release-prechecks runner kits came back" || ok "the release-prechecks runner kits stay retired"

echo "release-check-pins: $pass passed, $fail failed"
[ "$fail" = 0 ]
