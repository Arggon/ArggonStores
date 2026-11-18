#!/usr/bin/env bash
# T-PARITY (ADDENDUM-2 section 5): every PINNED_*_SHA in scripts/deploy/run-release-prechecks.sh
# equals the sha256 of the repo file it gates, and each .sha256 pin is exactly one line naming its
# own path. A PLACEHOLDER constant (Data's revised file not landed yet) is reported as PENDING and
# must have no repo file yet; the wrapper fails closed (exit 2) on it.
#   scripts/tests/release-check-pins.test.sh [repo-root]
set -uo pipefail
# ADO runs any "##vso[" or "##[" it sees on a step's stdout/stderr as a logging command (build
# 1533 executed a raw ##vso[task.complete] from a test name). So this suite runs itself as a
# child with all output captured, prints that output neutralized (##vso -> #\#vso, ##[ -> #\#[,
# any case), and fails (meta-test) if the raw output had any ##vso[ or ##[ at all. Tests still
# feed the real "##vso[" strings to the code under test; only what the harness prints changes.
if [ -z "${ADO_SAFE_HARNESS_CHILD:-}" ]; then
  _ado_f=(); [[ $- == *e* ]] && _ado_f+=(-e); [ -o pipefail ] && _ado_f+=(-o pipefail)
  _ado_cap="$(mktemp)"
  ADO_SAFE_HARNESS_CHILD=1 bash "${_ado_f[@]}" "${BASH_SOURCE[0]}" "$@" > "$_ado_cap" 2>&1 && _ado_rc=0 || _ado_rc=$?
  sed -e 's/##vso/#\\#vso/Ig' -e 's/##\[/#\\#[/g' "$_ado_cap"
  if grep -qiE '##vso\[|##\[' "$_ado_cap"; then
    echo "FAIL meta: this suite printed a raw ADO logging command prefix (shown neutralized above)"; _ado_rc=1
  else
    echo "ok   meta: no raw ##vso[ or ##[ in this suite's output" | sed -e 's/##vso/#\\#vso/g' -e 's/##\[/#\\#[/g'
  fi
  rm -f "$_ado_cap"; exit "$_ado_rc"
fi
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
            D3_EXACT_SHA:scripts/db/dayc/d3-owner-checks.dayB-post.exact \
            D3_SHAPES_SHA:scripts/db/dayc/d3-owner-checks.dayB-post.shapes \
            RD8_SHA:scripts/db/dayc/rd8-catalog-preview.sql; do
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
# R-D8 preview (Data must-fix 1 on #1313): every relation must be schema-qualified (`public.`), so a
# session search_path carrying a same-named shadow schema cannot make the G-8 hard gate return a
# false 0. `single_linker` is a CTE, not a relation. Qualified forms must be present too.
if grep -Eq '(FROM|JOIN)[[:space:]]+"(Products|Categories|StoreProducts)"' "$ROOT/scripts/db/dayc/rd8-catalog-preview.sql"; then
  ko "rd8-catalog-preview.sql has an unqualified relation (depends on session search_path)"
elif grep -qF 'FROM public."StoreProducts"' "$ROOT/scripts/db/dayc/rd8-catalog-preview.sql" \
     && grep -qF 'FROM public."Categories" c' "$ROOT/scripts/db/dayc/rd8-catalog-preview.sql" \
     && [ "$(grep -cF 'public."Products"' "$ROOT/scripts/db/dayc/rd8-catalog-preview.sql")" = 4 ]; then
  ok "rd8-catalog-preview.sql qualifies every relation (public.); no unqualified relation"
else
  ko "rd8-catalog-preview.sql public. qualification is incomplete"
fi
# The kit manifest line 96 sha for validate-prechecks.sql (2135 kit, not a draft).
[ "$(const PINNED_VALIDATE_SHA)" = d63c482adf0f049244658a29f9d95f7d1fbf34393d09cf6b71ffdcbe406c0d5e ] && ok "validate-prechecks.sql is the 2135 kit manifest line 96 file (d63c482a)" || ko "validate sha is not d63c482a"
# Architect M2 (#1313): the approved values are asserted LITERALLY (as #1312 does for its kit shas),
# so a re-pin that changes a file and its constant together is a deliberate, visible test edit.
# 2026-11-17 next-release re-derivation: PINNED_POST_SHA -> 60defbf7 (dayB head 20261114200851 /
# 107 rows). The gated file itself is unchanged except that pin pair; Security's re-issue/ACK is
# tracked on the release-prep PR (no gate verdict is claimed here).
for lit in PINNED_POST_SHA:60defbf74ecbede363099aeccb5bf3b72247c2b6007759be783abd18f8e58fe7 \
           PINNED_CAR_SHA:fa3c6c862ebd8fa044fed26cef9d9fb7c839de0cca767da2f42a734602990e91 \
           PINNED_D3_EXACT_SHA:fefa7021bee89f8824433f486568e5fad205d46063ba620eda405581d0a32895 \
           PINNED_D3_SHAPES_SHA:61b8a3bc3367c9bfc66e47d2a969e65dae2efa08c47676fec26d85f85d5f9419 \
           PINNED_SCAN_SHA:25b0123733a40696d30e757cb3bb8457e71c95cb1d50037a6244463f4047fba3 \
           PINNED_RD8_SHA:ef935ff1efece83afb12d4d3b9b56f026ecf9ca1f5d37762310171d9df1fea32; do
  [ "$(const "${lit%%:*}")" = "${lit#*:}" ] && ok "${lit%%:*} is the approved literal ${lit#*:}" || ko "${lit%%:*} is not the approved ${lit#*:}"
done
# dayC-w3t-verify retirement: the archived SQL+pin keep the original bytes/sha (the .sha256 file is
# kept byte-identical, so its path field names the pre-archive location); the live wrapper/pipeline
# carry no W3T constant or phase, and the pipeline phase list has 5 values (no dayC-w3t-verify).
W3T_ARCH="$ROOT/scripts/db/dayc/archive/w3t-verify-1036-2026-11-12.sql"
if [ -f "$W3T_ARCH" ] && [ "$(sha256sum "$W3T_ARCH" | cut -d' ' -f1)" = 76e2075b31d86507e6d0ebcd25a4a8e77b676f7f69549adaf8004d41aec9656c ] \
   && grep -qx '76e2075b31d86507e6d0ebcd25a4a8e77b676f7f69549adaf8004d41aec9656c  scripts/db/dayc/w3t-verify-1036.sql' "$ROOT/scripts/db/dayc/archive/w3t-verify-1036-2026-11-12.sha256" \
   && [ ! -e "$ROOT/scripts/db/dayc/w3t-verify-1036.sql" ] && [ ! -e "$ROOT/scripts/db/dayc/w3t-verify-1036.sha256" ] \
   && ! grep -vE '^[[:space:]]*#' "$ROOT/scripts/deploy/run-release-prechecks.sh" | grep -qE 'PINNED_W3T|W3T_P01_LINE|W3T_W03_LINE|W3T_W03B_ERE|W3T_SQL_FILE|W3T_PIN_FILE' \
   && ! grep -qE 'dayA\|dayB\|dayA-post\|dayB-post\|dayC-w3t-verify' "$ROOT/scripts/deploy/check-run-parameters.sh" \
   && ! grep -qE "^      - 'dayC-w3t-verify'$|RELEASE_PRECHECKS_PHASE=dayC-w3t-verify" "$ROOT/azure-pipelines.yml"; then
  ok "dayC-w3t-verify retirement: archived SQL+pin keep sha 76e2075b; no phase/constant remains in wrapper/pipeline"
else
  ko "dayC-w3t-verify retirement (archive/constants/pipeline)"
fi
echo "release-check-pins: $pass passed, $fail failed ($pending PENDING placeholder pins)"
[ "$fail" = 0 ]
