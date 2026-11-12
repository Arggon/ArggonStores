#!/usr/bin/env bash
# Read-only Day A / Day B precheck (release plan G7): run the pinned
# scripts/db/release-prechecks.sql as the migrator, then scripts/db/d3-owner-checks.sql
# (non-strict: no -v strict; both phases). Never applies migrations, never deploys,
# never starts db-scripts.
# Phase dayA-post (after W2, before W3): instead of release-prechecks, run the pinned
# 2135 kit copies scripts/db/release-postchecks.sql (-v phase=dayA) and
# scripts/db/grant-assertions.sql (-v phase=dayA) as hard stops, then the same
# non-strict d3-owner-checks.sql.
# Phase dayB-post (Day C, after W4/M57, the RELEASE-PLAN L325 #1291 hard stop): run, in
# this order, grant-assertions.sql -v phase=dayB, the pinned
# scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql (-v migrator only),
# release-postchecks.sql -v phase=dayB (-v migrator only) and the byte copy
# scripts/db/dayc/validate-prechecks.sql (VB1/VB1c re-run AFTER M28, where VB1c is required
# to PASS), scan both Option B streams with the runbook fence's dayc_scan
# (scripts/deploy/lib/dayc-scan.sh, pinned by sha), then the pinned d3-owner-checks.sql
# compared with the committed baseline (scripts/db/dayc/d3-owner-checks.dayB-post.{exact,shapes}).
# No WARNING is allowed on any dayB-post stream. The L330 re-run after cutover is the same phase,
# unchanged.
# Phase dayC-w3t-verify (Day C, between W3T and W4): ONLY the pinned
# scripts/db/dayc/w3t-verify-1036.sql. validate-prechecks/VB1c is deliberately NOT run here:
# W3T is a metadata-only bridge (adds the column + fill trigger, no backfill by design) and M27
# backfills, so VB1c is unsatisfiable between W3T and M27 (ADO 1571, 2026-11-11). VB1c runs
# post-W4/M28 in dayB-post instead. No d3.
# Phase dayB-validate (Day B 07:35 before W3, Day B VB1 slot after W3, Day C run 0): REQUIRES the
# literal argv `--validate-stage dayB-preW3|dayB-postW3|dayC-run0` (no default; missing/invalid exits 2
# before the token). Order: session guard, then the pinned R-D8/G-8 catalog-rows preview (preW3: >0
# is NO-GO before any other check; postW3/run0: INFO only, never a verdict on the rows), the exact
# history-head check for the stage (one head|<id>|rows|<n> line, whole-line compare against wrapper
# constants), validate-prechecks with VB1c 'not created yet' required, then d3-owner-checks judged on
# S02/S05 only (pinned shapes). Branches only on the parameter, never on live data.
#
# Auth: same as check-table-owners.sh (AzureCLI@2 session, Entra token as
# password, admin name looked up by the token's oid). The token only lives in
# PGPASSWORD for the psql child; never argv/logs. The job fails closed unless
# the principal is github-actions-arggonstores (object id
# fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc).
#
# Inputs: AZURE_RESOURCE_GROUP (required; CI pin: ArggonStoresProd),
# RELEASE_PRECHECKS_PHASE (dayA|dayB|dayA-post|dayB-post|dayC-w3t-verify|dayB-validate), PG_SERVER (default/CI pin
# postgres-cl-arggonstores), PG_DATABASE (default/CI pin stores).
# Test seams (local only; refused when TF_BUILD is set): AZ, PSQL, PIN_FILE,
# D3_PIN_FILE, POST_PIN_FILE, GA_PIN_FILE, CAR_PIN_FILE, W3T_PIN_FILE, VALIDATE_PIN_FILE, EXPECTED_MIGRATOR, EXPECTED_MIGRATOR_OID,
# EXPECTED_API_LOGIN, and the connection/libpq settings above. SQL_FILE, D3_SQL_FILE,
# POST_SQL_FILE, GA_SQL_FILE, CAR_SQL_FILE, W3T_SQL_FILE and VALIDATE_SQL_FILE must already be
# the repo kit paths. The d3 baseline files have no seam at all. Under TF_BUILD the wrapper also refuses a non-empty
# PGHOST/PGHOSTADDR/PGPORT/PGSERVICE/PGSERVICEFILE/PGSYSCONFDIR/PGDATABASE/PGUSER
# /PGSSLCERT/PGSSLKEY, and any PGSSLMODE other than verify-full or PGSSLROOTCERT
# other than system.
# The kits are copied to a 0700 temp dir, the copies are verified against the
# pins, and psql runs those copies (Security P3-2). sslmode is verify-full with
# the system CA bundle (Security P3-3).
# Exit codes: 0 PASSED, 1 precheck FAIL or psql failed, 2 usage/pin/phase/override,
# 3 auth failed.
set -euo pipefail
set +x
PINNED_AZ='az'
PINNED_PSQL='psql'
PINNED_PG_SERVER='postgres-cl-arggonstores'
PINNED_PG_DATABASE='stores'
PINNED_RG='ArggonStoresProd'
PINNED_SQL_FILE='scripts/db/release-prechecks.sql'
PINNED_PIN_FILE='scripts/db/release-prechecks.sha256'
PINNED_D3_SQL_FILE='scripts/db/d3-owner-checks.sql'
PINNED_D3_PIN_FILE='scripts/db/d3-owner-checks.sha256'
PINNED_POST_SQL_FILE='scripts/db/release-postchecks.sql'
PINNED_POST_PIN_FILE='scripts/db/release-postchecks.sha256'
PINNED_GA_SQL_FILE='scripts/db/grant-assertions.sql'
PINNED_GA_PIN_FILE='scripts/db/grant-assertions.sha256'
# dayA-post second pin (Architect A3 / Security S5): scripts/db/release-postchecks.sql and
# scripts/db/grant-assertions.sql are byte copies of kit FINAL-KIT-SET-20261110-2135
# (see scripts/db/README-release-checks.md). Change these values only with the kit, the
# manifest and Security's ack; a .sha256 pin-file edit alone (or pin + SQL) cannot move them.
# Keep this note here or in the README, never inside the .sql files (it would change their bytes).
PINNED_POST_SHA='51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880'
PINNED_GA_SHA='698430610062300fa2684a147323aff7128f5789583bed44130f87d3ec0d2b44'
# dayB-post (Security D1/D2): the pinned check-app-role @3e4ad07a is a byte copy of kit
# rehearsal/check-app-role@3e4ad07a-strict-followup.sql (kit sql/optb-pin.sha256 line 2). Together
# with PINNED_POST_SHA and PINNED_GA_SHA above, these hard-coded content shas replace the runbook
# fence's EXPECT_* pin-file compare for the pipeline runner: the pipeline phase is a second runner
# of the same bytes, not a downgrade. Changing ANY PINNED_*_SHA constant (POST, GA, CAR, SCAN) is a
# new Security gate (Security D1), never an edit on the day.
PINNED_CAR_SQL_FILE='scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql'
PINNED_CAR_PIN_FILE='scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sha256'
PINNED_CAR_SHA='fa3c6c862ebd8fa044fed26cef9d9fb7c839de0cca767da2f42a734602990e91'
# The runbook fence's dayc_scan, ported verbatim (scripts/tests/dayc-scan-parity.test.sh); sourced
# from its verified temp copy only after this sha matches, before the token fetch.
PINNED_SCAN_LIB='scripts/deploy/lib/dayc-scan.sh'
PINNED_SCAN_SHA='25b0123733a40696d30e757cb3bb8457e71c95cb1d50037a6244463f4047fba3'
# Security D2: check-app-role has no BEGIN READ ONLY / SET LOCAL timeouts in its frozen bytes, so
# its session gets read-only (run_psql), the timeouts and search_path at session level, for that
# one call only (and for the SHOW search_path logged right before it).
CAR_SESSION_PGOPTIONS='-c statement_timeout=60s -c lock_timeout=2s -c search_path=pg_catalog,public,pg_temp'
# Security D2(c) / ADDENDUM-2 P2-1: every Day C check psql call is preceded by #1312's session_guard
# (one fixed SESSION_GUARD_SQL: not superuser, kit test mode off, read-only; search_path logged only).
# ADDENDUM-2 (Day C verify and d3 in dayB-post). New pinned files; each content sha is a second pin
# (a .sha256 edit alone, or pin + SQL, cannot move them) and, like every PINNED_*_SHA, a Security gate.
PINNED_W3T_SQL_FILE='scripts/db/dayc/w3t-verify-1036.sql'
PINNED_W3T_PIN_FILE='scripts/db/dayc/w3t-verify-1036.sha256'
PINNED_VALIDATE_SQL_FILE='scripts/db/dayc/validate-prechecks.sql'
PINNED_VALIDATE_PIN_FILE='scripts/db/dayc/validate-prechecks.sha256'
PINNED_D3_EXACT_FILE='scripts/db/dayc/d3-owner-checks.dayB-post.exact'
PINNED_D3_SHAPES_FILE='scripts/db/dayc/d3-owner-checks.dayB-post.shapes'
# ADDENDUM-2 rev1 (Data, 014dd04b): w3t-verify W01-W10, d3 baselines with S02/S05 narrowed and the
# 13 fixed non-NOTICE lines pinned. Rev2 pins, gated by Security on #1313 at 5db727de (comment
# 6795309634); any change is a new file + sha and a re-gate.
PINNED_W3T_SHA='76e2075b31d86507e6d0ebcd25a4a8e77b676f7f69549adaf8004d41aec9656c'
PINNED_VALIDATE_SHA='d63c482adf0f049244658a29f9d95f7d1fbf34393d09cf6b71ffdcbe406c0d5e'
PINNED_D3_SHA='d47d9073c2ad010fe1a7e516582140f22f5da01b21f0628f0f93067e5d4b914f'
PINNED_D3_EXACT_SHA='fefa7021bee89f8824433f486568e5fad205d46063ba620eda405581d0a32895'
PINNED_D3_SHAPES_SHA='61b8a3bc3367c9bfc66e47d2a969e65dae2efa08c47676fec26d85f85d5f9419'
# --- Security-ACKed (ADDENDUM-2 section 9; #1313 gate at 5db727de, comment 6795309634): the 120s
# RO timeout and the d3 api_login constant. Isolated here so each is a one-line change; any change
# is a re-gate. ---
# Session statement_timeout for run_psql_ro (w3t-verify, validate-prechecks, d3 in dayB-post);
# 120s = validate-prechecks' own SET LOCAL value. Files that SET LOCAL 60s keep 60s inside their txn.
RO_STATEMENT_TIMEOUT='120s'
RO_SESSION_PGOPTIONS="-c statement_timeout=$RO_STATEMENT_TIMEOUT -c lock_timeout=2s"
# d3-owner-checks.sql requires -v api_login as well as -v migrator (kit L20-24): the only exception
# to "-v migrator only" in dayB-post. It is D3_DAYB_POST_API_LOGIN (below the identity pins): a
# wrapper constant with no env seam, so no run (CI or local) can override it.
# W3T head row count: rows=68 (the W3 target's 67 rows plus W3T; matches Data's proof 119). Amend
# with Data and Security before W3T, never live.
W3T_P01_LINE='NOTICE:  PASS W01 head=20261103180000_AddPaymentTransactionStoreIdFillTrigger1036 rows=68'
# W03 body pin (rev1 P3-2; Security decides LF-normalized + both raw forms vs CRLF only). The md5 is
# also inside w3t-verify-1036.sql, so a change here goes with a new file sha.
W3T_W03_LINE='NOTICE:  PASS W03 function public.payment_transactions_fill_store_id_1036() SECURITY INVOKER, returns trigger, plpgsql, search_path pinned, owner=migrator, body md5 fc04e2883ad2b37b6723cfa91a2ee77d'
W3T_W03B_ERE='NOTICE:  INFO W03b body raw md5=(0ddf983da9e77b987039e03ca5111c80 \(CRLF|fc04e2883ad2b37b6723cfa91a2ee77d \(LF) form\)'
# The d3 S02/S05 and D07/D11b/D13 patterns live one per line in d3-owner-checks.dayB-post.shapes
# (PINNED_D3_SHAPES_SHA above); narrowing or widening one is a new file + sha, nothing else.
# d3 in dayB-post prints exactly this many non-blank lines (rev1 P3-1: 8 shapes + 26 exact).
D3_DAYB_POST_LINES=34
# Data N1 (#1313 review at 5db727de): the baseline files' own shape, asserted on the verified copies
# before the token: .shapes is exactly 8 lines, all non-blank and unique (a duplicated pattern would
# otherwise pass the compare); .exact is exactly 26 non-blank lines (a multiset: one legit duplicate).
D3_SHAPES_LINES=8
D3_EXACT_LINES=26
# --- end Security-ACKed block ---
# dayB-validate: validateStage must match the migration history head EXACTLY (Data, corrected spec;
# Security ACK with conditions). One fixed-format line from public."__EFMigrationsHistory" through the
# guarded read-only runner, compared as a WHOLE line with head|<id>|rows|<n> built from these constants.
# NOT overridable (no env, argv or parameter seam); any change here is a Security re-gate.
# The row counts are INFERRED from master=41 history rows (+ W1 3 + W2 1 = 45; + W3 M05..M26 22 = 67).
# If Day A's G7 C03 does not show rows=41, they are re-pinned through a gate together with #1312's
# P01 (rows=45). Note: w3t-verify's rows=68 (W3T_P01_LINE) is AFTER W3T.
W2_HEAD_MIGRATION_ID='20261024180000_AddAppDbRole'
W2_HEAD_ROWS=45
W3_TARGET_MIGRATION_ID='20261103140000_AddWebhookEventsPlatformProviderReferenceUnique'
W3_TARGET_ROWS=67
HISTORY_HEAD_SQL="SELECT 'head|'||coalesce(max(\"MigrationId\"),'')||'|rows|'||count(*) FROM public.\"__EFMigrationsHistory\""
# R-D8 / G-8 hard gate (Data condition 5 / PR-2; release-plan G-8). A read-only preview of the
# catalog rows created between the Day A wave and Day B: rows still at the AddCatalogOwnership
# default that a re-run of AddCatalogOwnership.BackfillSql (as the migrator) would now store-own.
# Runs in the dayB-validate phase only, by validateStage:
#   * dayB-preW3: >0 is NO-GO (fixed text), before the history-head check and before any
#     go/no-go #1; the backfill must be re-run as the migrator first.
#   * dayB-postW3 / dayC-run0: INFO only. The rows never produce a GO/NO-GO verdict; a non-zero
#     count emits the single ADO SucceededWithIssues notification literal (INFO, still GO).
# The preview SQL is a pinned file (its .sha256 and this hard-coded sha, both checked before any
# token). It is a SELECT-only read-only query, and no SQL or query output ever enters a ##vso line.
PINNED_RD8_SQL_FILE='scripts/db/dayc/rd8-catalog-preview.sql'
PINNED_RD8_PIN_FILE='scripts/db/dayc/rd8-catalog-preview.sha256'
PINNED_RD8_SHA='ef935ff1efece83afb12d4d3b9b56f026ecf9ca1f5d37762310171d9df1fea32'
RD8_LINE_ERE='^rd8\|catalog_rows\|[0-9]+$'
# A single fixed notification literal for the non-preW3 stages (INFO only; the rows are never a verdict).
RD8_INFO_NOTICE='##vso[task.complete result=SucceededWithIssues;]'
# azure-pipelines.yml's validateStage placeholder for every phase except dayB-validate (see the yml
# comment: ADO cannot start a CI/PR run of a parameter without a default). It is never a valid stage.
VALIDATE_STAGE_NOT_SET='notSet'
# The one WARNING a healthy release-postchecks dayA prints (kit sql/release-postchecks.sql:192;
# M57 is absent at Day A, so option B is inert). Whole line after the psql prefix strip, two
# spaces after "WARNING:". Allowed exactly once, and only for postchecks in dayA-post.
POST_DAYA_WARN_ALLOW='WARNING:  strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL'
# Session guard (Security P2-1/P3-1; G-1 hardening in PR-2): one fixed query, run through run_psql
# before the first database check in every phase. Each condition is computed IN SQL as its own
# boolean, so no server-side setting text can reach the verdict fields (G-1: a crafted
# arggon.check_ci such as '|on|x' could shift the old '|'-joined raw fields past a prefix test).
# It must return exactly one row, and that row must match the WHOLE line
#   session_guard|super_off=true|check_ci_empty=true|read_only=true|search_path_hex=<hex>
# where <hex> is [0-9a-f]* only (search_path is hex-encoded so it can carry no '|', newline or
# ##vso; it is decoded only for the fixed-format log line). No prefix match.
SESSION_GUARD_SQL="SELECT 'session_guard|super_off='||(current_setting('is_superuser')='off')::text||'|check_ci_empty='||(coalesce(current_setting('arggon.check_ci',true),'')='')::text||'|read_only='||(current_setting('transaction_read_only')='on')::text||'|search_path_hex='||encode(convert_to(current_setting('search_path'),'UTF8'),'hex')"
SESSION_GUARD_OK_FIELDS='session_guard|super_off=true|check_ci_empty=true|read_only=true|search_path_hex='
SESSION_GUARD_LINE_ERE='^session_guard\|super_off=true\|check_ci_empty=true\|read_only=true\|search_path_hex=([0-9a-f][0-9a-f])*$'
# TODO(search_path, Data): prod's session search_path is NOT confirmed yet. While this is empty the
# guard only LOGS search_path (fixed format); set it to the confirmed value (e.g. '"$user", public')
# to make the guard require it exactly. Change it only with Data's confirmation and Security's ack.
EXPECTED_SESSION_SEARCH_PATH=''
PINNED_EXPECTED_MIGRATOR='github-actions-arggonstores'
PINNED_EXPECTED_MIGRATOR_OID='fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc'
PINNED_EXPECTED_API_LOGIN='api_identity-zte5gyclyjcfe'
D3_DAYB_POST_API_LOGIN="$PINNED_EXPECTED_API_LOGIN" # SECURITY ACK: d3 -v api_login in dayB-post (constant)

AZ="${AZ:-$PINNED_AZ}"; PSQL="${PSQL:-$PINNED_PSQL}"
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-$PINNED_PG_SERVER}"
PG_DATABASE="${PG_DATABASE:-$PINNED_PG_DATABASE}"
SQL_FILE="${SQL_FILE:-$PINNED_SQL_FILE}"
PIN_FILE="${PIN_FILE:-$PINNED_PIN_FILE}"
D3_SQL_FILE="${D3_SQL_FILE:-$PINNED_D3_SQL_FILE}"
D3_PIN_FILE="${D3_PIN_FILE:-$PINNED_D3_PIN_FILE}"
POST_SQL_FILE="${POST_SQL_FILE:-$PINNED_POST_SQL_FILE}"
POST_PIN_FILE="${POST_PIN_FILE:-$PINNED_POST_PIN_FILE}"
GA_SQL_FILE="${GA_SQL_FILE:-$PINNED_GA_SQL_FILE}"
GA_PIN_FILE="${GA_PIN_FILE:-$PINNED_GA_PIN_FILE}"
CAR_SQL_FILE="${CAR_SQL_FILE:-$PINNED_CAR_SQL_FILE}"
CAR_PIN_FILE="${CAR_PIN_FILE:-$PINNED_CAR_PIN_FILE}"
W3T_SQL_FILE="${W3T_SQL_FILE:-$PINNED_W3T_SQL_FILE}"
W3T_PIN_FILE="${W3T_PIN_FILE:-$PINNED_W3T_PIN_FILE}"
VALIDATE_SQL_FILE="${VALIDATE_SQL_FILE:-$PINNED_VALIDATE_SQL_FILE}"
VALIDATE_PIN_FILE="${VALIDATE_PIN_FILE:-$PINNED_VALIDATE_PIN_FILE}"
RD8_SQL_FILE="${RD8_SQL_FILE:-$PINNED_RD8_SQL_FILE}"
RD8_PIN_FILE="${RD8_PIN_FILE:-$PINNED_RD8_PIN_FILE}"
EXPECTED_MIGRATOR="${EXPECTED_MIGRATOR:-$PINNED_EXPECTED_MIGRATOR}"
EXPECTED_MIGRATOR_OID="${EXPECTED_MIGRATOR_OID:-$PINNED_EXPECTED_MIGRATOR_OID}"
EXPECTED_API_LOGIN="${EXPECTED_API_LOGIN:-$PINNED_EXPECTED_API_LOGIN}"
phase="${RELEASE_PRECHECKS_PHASE:-}"
# validateStage arrives ONLY as a literal argv value: `--validate-stage <stage>` (or no arguments).
validate_stage=""
case "$#" in
  0) ;;
  2) [ "$1" = --validate-stage ] || { echo "##vso[task.logissue type=error]usage: run-release-prechecks.sh [--validate-stage <stage>]" >&2; exit 2; }
     validate_stage="$2" ;;
  *) echo "##vso[task.logissue type=error]usage: run-release-prechecks.sh [--validate-stage <stage>]" >&2; exit 2 ;;
esac

refuse_override() {
  echo "##vso[task.logissue type=error]$1 is pinned for CI and was overridden; release precheck stopped." >&2
  exit 2
}
# Security P3-1: under TF_BUILD, every overridable setting must match its pin.
# Test seams are local-only. An explicit YAML mapping shadows the variable group.
if [ -n "${TF_BUILD:-}" ]; then
  [ "$AZ" = "$PINNED_AZ" ] || refuse_override AZ
  [ "$PSQL" = "$PINNED_PSQL" ] || refuse_override PSQL
  [ "$PG_SERVER" = "$PINNED_PG_SERVER" ] || refuse_override PG_SERVER
  [ "$PG_DATABASE" = "$PINNED_PG_DATABASE" ] || refuse_override PG_DATABASE
  [ "$AZURE_RESOURCE_GROUP" = "$PINNED_RG" ] || refuse_override AZURE_RESOURCE_GROUP
  [ "$SQL_FILE" = "$PINNED_SQL_FILE" ] || refuse_override SQL_FILE
  [ "$PIN_FILE" = "$PINNED_PIN_FILE" ] || refuse_override PIN_FILE
  [ "$D3_SQL_FILE" = "$PINNED_D3_SQL_FILE" ] || refuse_override D3_SQL_FILE
  [ "$D3_PIN_FILE" = "$PINNED_D3_PIN_FILE" ] || refuse_override D3_PIN_FILE
  [ "$POST_SQL_FILE" = "$PINNED_POST_SQL_FILE" ] || refuse_override POST_SQL_FILE
  [ "$POST_PIN_FILE" = "$PINNED_POST_PIN_FILE" ] || refuse_override POST_PIN_FILE
  [ "$GA_SQL_FILE" = "$PINNED_GA_SQL_FILE" ] || refuse_override GA_SQL_FILE
  [ "$GA_PIN_FILE" = "$PINNED_GA_PIN_FILE" ] || refuse_override GA_PIN_FILE
  [ "$CAR_SQL_FILE" = "$PINNED_CAR_SQL_FILE" ] || refuse_override CAR_SQL_FILE
  [ "$CAR_PIN_FILE" = "$PINNED_CAR_PIN_FILE" ] || refuse_override CAR_PIN_FILE
  [ "$W3T_SQL_FILE" = "$PINNED_W3T_SQL_FILE" ] || refuse_override W3T_SQL_FILE
  [ "$W3T_PIN_FILE" = "$PINNED_W3T_PIN_FILE" ] || refuse_override W3T_PIN_FILE
  [ "$VALIDATE_SQL_FILE" = "$PINNED_VALIDATE_SQL_FILE" ] || refuse_override VALIDATE_SQL_FILE
  [ "$VALIDATE_PIN_FILE" = "$PINNED_VALIDATE_PIN_FILE" ] || refuse_override VALIDATE_PIN_FILE
  [ "$RD8_SQL_FILE" = "$PINNED_RD8_SQL_FILE" ] || refuse_override RD8_SQL_FILE
  [ "$RD8_PIN_FILE" = "$PINNED_RD8_PIN_FILE" ] || refuse_override RD8_PIN_FILE
  [ "$EXPECTED_MIGRATOR" = "$PINNED_EXPECTED_MIGRATOR" ] || refuse_override EXPECTED_MIGRATOR
  [ "$EXPECTED_MIGRATOR_OID" = "$PINNED_EXPECTED_MIGRATOR_OID" ] || refuse_override EXPECTED_MIGRATOR_OID
  [ "$EXPECTED_API_LOGIN" = "$PINNED_EXPECTED_API_LOGIN" ] || refuse_override EXPECTED_API_LOGIN
  for v in PGHOST PGHOSTADDR PGPORT PGSERVICE PGSERVICEFILE PGSYSCONFDIR PGDATABASE PGUSER PGSSLCERT PGSSLKEY; do
    [ -z "${!v:-}" ] || refuse_override "$v"
  done
  case "${PGSSLMODE:-}" in
    ''|verify-full) ;;
    *) refuse_override PGSSLMODE ;;
  esac
  case "${PGSSLROOTCERT:-}" in
    ''|system) ;;
    *) refuse_override PGSSLROOTCERT ;;
  esac
fi

[[ "$PG_SERVER" =~ ^[a-z0-9-]+$ ]] || { echo "##vso[task.logissue type=error]PG_SERVER is invalid: use the Azure server name (lowercase letters, digits, '-')." >&2; exit 2; }
[[ "$PG_DATABASE" =~ ^[A-Za-z0-9_]+$ ]] || { echo "##vso[task.logissue type=error]PG_DATABASE is invalid: use letters, digits or '_'." >&2; exit 2; }
[[ "$EXPECTED_API_LOGIN" =~ ^[A-Za-z0-9_-]+$ ]] || { echo "##vso[task.logissue type=error]EXPECTED_API_LOGIN is invalid: use letters, digits, '_' or '-'." >&2; exit 2; }
case "$phase" in
  dayA|dayB|dayA-post|dayB-post|dayC-w3t-verify|dayB-validate) ;;
  *) echo "##vso[task.logissue type=error]RELEASE_PRECHECKS_PHASE is invalid: use dayA, dayB, dayA-post, dayB-post, dayC-w3t-verify or dayB-validate." >&2; exit 2 ;;
esac
if [ "$phase" = dayB-validate ]; then
  case "$validate_stage" in
    dayB-preW3|dayB-postW3|dayC-run0) ;;
    *) echo "##vso[task.logissue type=error]validateStage is missing or invalid: dayB-validate needs dayB-preW3, dayB-postW3 or dayC-run0 (no default)." >&2; exit 2 ;;
  esac
else
  case "$validate_stage" in
    ''|"$VALIDATE_STAGE_NOT_SET") ;;
    *) echo "##vso[task.logissue type=error]validateStage is only allowed with RELEASE_PRECHECKS_PHASE=dayB-validate." >&2; exit 2 ;;
  esac
fi
case "$SQL_FILE" in
  scripts/db/release-prechecks.sql) ;;
  *) echo "##vso[task.logissue type=error]SQL_FILE must be scripts/db/release-prechecks.sql." >&2; exit 2 ;;
esac
case "$D3_SQL_FILE" in
  scripts/db/d3-owner-checks.sql) ;;
  *) echo "##vso[task.logissue type=error]D3_SQL_FILE must be scripts/db/d3-owner-checks.sql." >&2; exit 2 ;;
esac
# Test seam: allow an alternate pin path; the pin's path field must still name the SQL file.
[[ "$PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]PIN_FILE is invalid." >&2; exit 2; }
[[ "$D3_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]D3_PIN_FILE is invalid." >&2; exit 2; }
case "$POST_SQL_FILE" in
  scripts/db/release-postchecks.sql) ;;
  *) echo "##vso[task.logissue type=error]POST_SQL_FILE must be scripts/db/release-postchecks.sql." >&2; exit 2 ;;
esac
case "$GA_SQL_FILE" in
  scripts/db/grant-assertions.sql) ;;
  *) echo "##vso[task.logissue type=error]GA_SQL_FILE must be scripts/db/grant-assertions.sql." >&2; exit 2 ;;
esac
[[ "$POST_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]POST_PIN_FILE is invalid." >&2; exit 2; }
[[ "$GA_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]GA_PIN_FILE is invalid." >&2; exit 2; }
case "$CAR_SQL_FILE" in
  scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql) ;;
  *) echo "##vso[task.logissue type=error]CAR_SQL_FILE must be scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql." >&2; exit 2 ;;
esac
[[ "$CAR_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]CAR_PIN_FILE is invalid." >&2; exit 2; }
case "$W3T_SQL_FILE" in
  scripts/db/dayc/w3t-verify-1036.sql) ;;
  *) echo "##vso[task.logissue type=error]W3T_SQL_FILE must be scripts/db/dayc/w3t-verify-1036.sql." >&2; exit 2 ;;
esac
case "$VALIDATE_SQL_FILE" in
  scripts/db/dayc/validate-prechecks.sql) ;;
  *) echo "##vso[task.logissue type=error]VALIDATE_SQL_FILE must be scripts/db/dayc/validate-prechecks.sql." >&2; exit 2 ;;
esac
[[ "$W3T_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]W3T_PIN_FILE is invalid." >&2; exit 2; }
[[ "$VALIDATE_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]VALIDATE_PIN_FILE is invalid." >&2; exit 2; }
case "$RD8_SQL_FILE" in
  scripts/db/dayc/rd8-catalog-preview.sql) ;;
  *) echo "##vso[task.logissue type=error]RD8_SQL_FILE must be scripts/db/dayc/rd8-catalog-preview.sql." >&2; exit 2 ;;
esac
[[ "$RD8_PIN_FILE" == *".."* ]] && { echo "##vso[task.logissue type=error]RD8_PIN_FILE is invalid." >&2; exit 2; }

command -v "$PSQL" >/dev/null || { echo "##vso[task.logissue type=error]psql not found on this agent (install postgresql-client)." >&2; exit 1; }
neutralize() { sed -u 's/##\([vV][sS][oO]\)/#~#\1/g; s/##\[/#~#[/g'; }
mask() { if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$1"; fi; }

# Security P3-2: copy both kits into a private temp dir, verify the copies
# against the pins, and run those same copies (no TOCTOU on the repo path).
kitdir=""
cleanup_kitdir() { [ -n "${kitdir:-}" ] && [ -d "$kitdir" ] && rm -rf "$kitdir"; }
trap cleanup_kitdir EXIT
kitdir="$(mktemp -d "${TMPDIR:-/tmp}/release-prechecks.XXXXXX")"
chmod 700 "$kitdir"

# Verify the source pin (one GNU sha256sum line naming the kit path), copy the
# kit, and bind the run to the verified copy. Sets the nameref to the copy path.
prepare_kit() {
  local src_sql="$1" src_pin="$2" label="$3"
  local -n _dest="$4"
  [ ! -L "$src_sql" ] || { echo "##vso[task.logissue type=error]$label must not be a symlink." >&2; exit 2; }
  [ ! -L "$src_pin" ] || { echo "##vso[task.logissue type=error]$label sha256 pin must not be a symlink." >&2; exit 2; }
  [ -f "$src_sql" ] && [ -r "$src_sql" ] || { echo "##vso[task.logissue type=error]$label is missing or unreadable." >&2; exit 2; }
  [ -f "$src_pin" ] && [ -r "$src_pin" ] && [ -s "$src_pin" ] || { echo "##vso[task.logissue type=error]$label sha256 pin is missing, unreadable or empty." >&2; exit 2; }
  local pin_lines pin_path pin_hash
  pin_lines="$(wc -l < "$src_pin" | tr -d ' ')"
  pin_path="$(awk 'NF{print $2; exit}' "$src_pin")"
  pin_hash="$(awk 'NF{print $1; exit}' "$src_pin")"
  if [ "$pin_lines" != 1 ] || [ "$pin_path" != "$src_sql" ]; then
    echo "##vso[task.logissue type=error]$label sha256 pin must be exactly one line naming $src_sql." >&2
    exit 2
  fi
  [[ "$pin_hash" =~ ^[0-9a-f]{64}$ ]] || { echo "##vso[task.logissue type=error]$label sha256 pin hash is invalid." >&2; exit 2; }
  _dest="$kitdir/$(basename "$src_sql")"
  cp -- "$src_sql" "$_dest"
  chmod 600 "$_dest" || true
  [ ! -L "$_dest" ] || { echo "##vso[task.logissue type=error]$label copy must not be a symlink." >&2; exit 2; }
  local got pin_for_copy
  got="$(sha256sum -- "$_dest" | awk '{print $1}')"
  pin_for_copy="$kitdir/$(basename "$src_pin")"
  printf '%s  %s\n' "$pin_hash" "$_dest" > "$pin_for_copy"
  if [ "$got" != "$pin_hash" ] || ! sha256sum --strict -c "$pin_for_copy" >/dev/null; then
    echo "##vso[task.logissue type=error]$label copy does not match its sha256 pin; precheck stopped." >&2
    exit 2
  fi
  echo "Kit pin OK: $src_sql matches $src_pin (verified copy sha256 $got)" | neutralize
}

SQL_COPY=""
D3_COPY=""
POST_COPY=""
GA_COPY=""
CAR_COPY=""
SCAN_COPY=""
W3T_COPY=""
VALIDATE_COPY=""
RD8_COPY=""
D3_EXACT_COPY=""
D3_SHAPES_COPY=""
if [ "$phase" = dayA-post ]; then
  # Both pins (the .sha256 file and the hard-coded 2135 value) are checked on the
  # verified copies before any token is fetched.
  prepare_kit "$POST_SQL_FILE" "$POST_PIN_FILE" "release-postchecks.sql" POST_COPY
  prepare_kit "$GA_SQL_FILE" "$GA_PIN_FILE" "grant-assertions.sql" GA_COPY
  [ "$(sha256sum -- "$POST_COPY" | awk '{print $1}')" = "$PINNED_POST_SHA" ] \
    || { echo "##vso[task.logissue type=error]release-postchecks.sql is not the 2135 kit file; stopped." >&2; exit 2; }
  [ "$(sha256sum -- "$GA_COPY" | awk '{print $1}')" = "$PINNED_GA_SHA" ] \
    || { echo "##vso[task.logissue type=error]grant-assertions.sql is not the 2135 kit file; stopped." >&2; exit 2; }
elif [ "$phase" = dayB-post ]; then
  # Day C (Security D1): each .sha256 pin AND the hard-coded content sha, on the verified
  # copies, in run order (GA, check-app-role, postchecks, validate-prechecks), before any token is fetched.
  prepare_kit "$GA_SQL_FILE" "$GA_PIN_FILE" "grant-assertions.sql" GA_COPY
  prepare_kit "$CAR_SQL_FILE" "$CAR_PIN_FILE" "check-app-role@3e4ad07a-strict-followup.sql" CAR_COPY
  prepare_kit "$POST_SQL_FILE" "$POST_PIN_FILE" "release-postchecks.sql" POST_COPY
  prepare_kit "$VALIDATE_SQL_FILE" "$VALIDATE_PIN_FILE" "validate-prechecks.sql" VALIDATE_COPY
  [ "$(sha256sum -- "$GA_COPY" | awk '{print $1}')" = "$PINNED_GA_SHA" ] \
    || { echo "##vso[task.logissue type=error]grant-assertions.sql is not the 2135 kit file; stopped." >&2; exit 2; }
  [ "$(sha256sum -- "$CAR_COPY" | awk '{print $1}')" = "$PINNED_CAR_SHA" ] \
    || { echo "##vso[task.logissue type=error]check-app-role@3e4ad07a-strict-followup.sql is not the gated fa3c6c86 file; stopped." >&2; exit 2; }
  [ "$(sha256sum -- "$POST_COPY" | awk '{print $1}')" = "$PINNED_POST_SHA" ] \
    || { echo "##vso[task.logissue type=error]release-postchecks.sql is not the 2135 kit file; stopped." >&2; exit 2; }
  [ "$(sha256sum -- "$VALIDATE_COPY" | awk '{print $1}')" = "$PINNED_VALIDATE_SHA" ] \
    || { echo "##vso[task.logissue type=error]validate-prechecks.sql is not the 2135 kit file; stopped." >&2; exit 2; }
  # The dayc_scan lib: copy, verify the copy against PINNED_SCAN_SHA, source the copy.
  [ ! -L "$PINNED_SCAN_LIB" ] && [ ! -L "$(dirname "$PINNED_SCAN_LIB")" ] && [ -f "$PINNED_SCAN_LIB" ] && [ -r "$PINNED_SCAN_LIB" ] \
    || { echo "##vso[task.logissue type=error]dayc-scan.sh is missing, unreadable or a symlink; stopped." >&2; exit 2; }
  SCAN_COPY="$kitdir/dayc-scan.sh"
  cp -- "$PINNED_SCAN_LIB" "$SCAN_COPY"
  chmod 600 "$SCAN_COPY" || true
  scan_got="$(sha256sum -- "$SCAN_COPY" | awk '{print $1}')"
  [ ! -L "$SCAN_COPY" ] && [ "$scan_got" = "$PINNED_SCAN_SHA" ] \
    || { echo "##vso[task.logissue type=error]dayc-scan.sh is not the pinned runbook port; stopped." >&2; exit 2; }
  echo "Scan lib pin OK: $PINNED_SCAN_LIB (verified copy sha256 $scan_got)" | neutralize
  # shellcheck source=/dev/null
  . "$SCAN_COPY"
  # Security D3: the 30 exact option B lines, read from the verified lib (the LALLOW heredoc).
  LALLOW_SET="$(sed -n "/<<'LALLOW'/,/^LALLOW\$/p" "$SCAN_COPY" | grep '^NOTICE:  ' || true)"
  [ "$(sort -u <<<"$LALLOW_SET" | grep -c 'option B L')" = 30 ] && [ "$(grep -c . <<<"$LALLOW_SET")" = 30 ] \
    || { echo "##vso[task.logissue type=error]dayc-scan.sh does not carry the 30 exact option B lines; stopped." >&2; exit 2; }
elif [ "$phase" = dayB-validate ]; then
  prepare_kit "$VALIDATE_SQL_FILE" "$VALIDATE_PIN_FILE" "validate-prechecks.sql" VALIDATE_COPY
  [ "$(sha256sum -- "$VALIDATE_COPY" | awk '{print $1}')" = "$PINNED_VALIDATE_SHA" ] \
    || { echo "##vso[task.logissue type=error]validate-prechecks.sql is not the 2135 kit file; stopped." >&2; exit 2; }
  # R-D8/G-8 preview: pinned SQL + hard-coded sha, both before the token (like every other check).
  prepare_kit "$RD8_SQL_FILE" "$RD8_PIN_FILE" "rd8-catalog-preview.sql" RD8_COPY
  [ "$(sha256sum -- "$RD8_COPY" | awk '{print $1}')" = "$PINNED_RD8_SHA" ] \
    || { echo "##vso[task.logissue type=error]R-D8 catalog preview (rd8-catalog-preview.sql) is not the pinned gated file; stopped." >&2; exit 2; }
elif [ "$phase" = dayC-w3t-verify ]; then
  # Only the bridge verification runs here. validate-prechecks/VB1c moved to dayB-post after
  # W4/M28: between W3T and M27 the nullable column exists but is not backfilled, so the
  # post-M28 VB1c PASS form is unsatisfiable at this slot (ADO 1571, 2026-11-11).
  prepare_kit "$W3T_SQL_FILE" "$W3T_PIN_FILE" "w3t-verify-1036.sql" W3T_COPY
  [ "$(sha256sum -- "$W3T_COPY" | awk '{print $1}')" = "$PINNED_W3T_SHA" ] \
    || { echo "##vso[task.logissue type=error]w3t-verify-1036.sql is not the gated file; stopped." >&2; exit 2; }
else
  prepare_kit "$SQL_FILE" "$PIN_FILE" "release-prechecks.sql" SQL_COPY
fi
prepare_kit "$D3_SQL_FILE" "$D3_PIN_FILE" "d3-owner-checks.sql" D3_COPY
prepare_baseline() { # $1 repo path, $2 pinned sha, $3 nameref for the copy
  local -n _bl="$3"
  [ ! -L "$1" ] && [ ! -L "$(dirname "$1")" ] && [ -f "$1" ] && [ -r "$1" ] && [ -s "$1" ] \
    || { echo "##vso[task.logissue type=error]a d3 baseline file is missing, empty or a symlink; stopped." >&2; exit 2; }
  _bl="$kitdir/$(basename "$1")"
  cp -- "$1" "$_bl"
  chmod 600 "$_bl" || true
  [ ! -L "$_bl" ] && [ "$(sha256sum -- "$_bl" | awk '{print $1}')" = "$2" ] \
    || { echo "##vso[task.logissue type=error]a d3 baseline file is not the pinned file; stopped." >&2; exit 2; }
  echo "Baseline pin OK: $1 (verified copy sha256 $2)" | neutralize
}
if [ "$phase" = dayB-validate ]; then
  # d3 in dayB-validate is judged on S02/S05 only, against the same pinned .shapes file (verified copy).
  [ "$(sha256sum -- "$D3_COPY" | awk '{print $1}')" = "$PINNED_D3_SHA" ] \
    || { echo "##vso[task.logissue type=error]d3-owner-checks.sql is not the pinned file; stopped." >&2; exit 2; }
  prepare_baseline "$PINNED_D3_SHAPES_FILE" "$PINNED_D3_SHAPES_SHA" D3_SHAPES_COPY
  [ "$(grep -c '' "$D3_SHAPES_COPY")" = "$D3_SHAPES_LINES" ] && [ "$(grep -c . "$D3_SHAPES_COPY")" = "$D3_SHAPES_LINES" ] \
    && [ "$(sort -u -- "$D3_SHAPES_COPY" | grep -c .)" = "$D3_SHAPES_LINES" ] \
    || { echo "##vso[task.logissue type=error]a d3 baseline file does not have the pinned line count (.shapes 8 unique, .exact 26); stopped." >&2; exit 2; }
  D3_S02_ERE="$(grep '^\^NOTICE:  S02 ' "$D3_SHAPES_COPY" || true)"
  D3_S05_ERE="$(grep '^\^NOTICE:  S05 ' "$D3_SHAPES_COPY" || true)"
  [ "$(grep -c . <<<"$D3_S02_ERE")" = 1 ] && [ "$(grep -c . <<<"$D3_S05_ERE")" = 1 ] \
    || { echo "##vso[task.logissue type=error]the pinned d3 shapes file does not carry exactly one S02 and one S05 pattern; stopped." >&2; exit 2; }
fi
if [ "$phase" = dayB-post ]; then
  # d3 in dayB-post: its content sha, and the committed baseline files (no seam; copied into the
  # 0700 kitdir, verified, and read only from the copies), all before the token.
  [ "$(sha256sum -- "$D3_COPY" | awk '{print $1}')" = "$PINNED_D3_SHA" ] \
    || { echo "##vso[task.logissue type=error]d3-owner-checks.sql is not the pinned file; stopped." >&2; exit 2; }
  prepare_baseline "$PINNED_D3_EXACT_FILE" "$PINNED_D3_EXACT_SHA" D3_EXACT_COPY
  prepare_baseline "$PINNED_D3_SHAPES_FILE" "$PINNED_D3_SHAPES_SHA" D3_SHAPES_COPY
  [ "$(grep -c '' "$D3_SHAPES_COPY")" = "$D3_SHAPES_LINES" ] && [ "$(grep -c . "$D3_SHAPES_COPY")" = "$D3_SHAPES_LINES" ] \
    && [ "$(sort -u -- "$D3_SHAPES_COPY" | grep -c .)" = "$D3_SHAPES_LINES" ] \
    && [ "$(grep -c '' "$D3_EXACT_COPY")" = "$D3_EXACT_LINES" ] && [ "$(grep -c . "$D3_EXACT_COPY")" = "$D3_EXACT_LINES" ] \
    || { echo "##vso[task.logissue type=error]a d3 baseline file does not have the pinned line count (.shapes 8 unique, .exact 26); stopped." >&2; exit 2; }
fi

if ! token="$("$AZ" account get-access-token --resource-type oss-rdbms --query accessToken -o tsv 2>/dev/null)" || [ -z "$token" ]; then
  echo "##vso[task.logissue type=error]Could not get an Entra token for Postgres; release precheck stopped." >&2; exit 3
fi
mask "$token"
oid="$(cut -d. -f2 <<<"$token" | tr '_-' '/+' | { b="$(cat)"; while [ $(( ${#b} % 4 )) -ne 0 ]; do b="$b="; done; printf '%s' "$b"; } | base64 -d 2>/dev/null | jq -r '.oid // empty' 2>/dev/null || true)"
[ -n "$oid" ] || { echo "##vso[task.logissue type=error]Entra token has no oid claim; release precheck stopped." >&2; exit 3; }
if [ "$oid" != "$EXPECTED_MIGRATOR_OID" ]; then
  echo "##vso[task.logissue type=error]Entra token oid is not the migrator; release precheck stopped." >&2; exit 3
fi
user="$("$AZ" postgres flexible-server microsoft-entra-admin list -g "$AZURE_RESOURCE_GROUP" -s "$PG_SERVER" \
         --query "[?objectId=='$oid'].principalName | [0]" -o tsv 2>/dev/null || true)"
if [ -z "$user" ] || [ "$user" = "None" ]; then
  echo "##vso[task.logissue type=error]The deploy service principal is not a Microsoft Entra admin on $PG_SERVER; release precheck stopped." >&2; exit 3
fi
if [ "$user" != "$EXPECTED_MIGRATOR" ]; then
  echo "##vso[task.logissue type=error]Release prechecks must run as the migrator $EXPECTED_MIGRATOR, not as another Entra admin; precheck stopped." >&2; exit 3
fi
echo "== Release checks phase=$phase on $PG_SERVER/$PG_DATABASE as $user (read-only)" | neutralize

run_psql() {
  # Optional leading flags (any order, each at most once):
  #   --short-timeouts (session guard, SHOW search_path; Security P3-2): statement_timeout=120s, lock_timeout=2s.
  #   --pgoptions-extra '<-c ...>' (Security D2(a), PR-2): appends session settings for that one call.
  # There is one run_psql (never fork it), so the env -u list and the token handling cannot drift.
  local pgopt='-c default_transaction_read_only=on' t0
  t0="$(date +%s%3N)"
  while :; do
    case "${1:-}" in
      --short-timeouts) pgopt="$pgopt -c statement_timeout=120s -c lock_timeout=2s"; shift ;;
      --pgoptions-extra) pgopt="$pgopt $2"; shift 2 ;;
      *) break ;;
    esac
  done
  # Security P3-1/P3-3/P3-5: drop inherited libpq redirects; pin verify-full + system CA.
  # Prefix assignments (not env NAME=value) keep the token off /usr/bin/env's argv.
  # Do not add PGPASSWORD, PGSSLMODE, PGSSLROOTCERT, PGCONNECT_TIMEOUT or PGOPTIONS
  # to the env -u list — env would unset them after the prefix and psql would get no token.
  # Also drop SSL_CERT_FILE / SSL_CERT_DIR: OpenSSL honors them and could redirect
  # the trust store under sslrootcert=system.
  PGPASSWORD="$token" PGSSLMODE=verify-full PGSSLROOTCERT=system PGCONNECT_TIMEOUT=20 \
    PGOPTIONS="$pgopt" \
    env -u PGHOST -u PGHOSTADDR -u PGPORT -u PGSERVICE -u PGSERVICEFILE -u PGSYSCONFDIR \
    -u PGDATABASE -u PGUSER -u PGSSLCERT -u PGSSLKEY -u SSL_CERT_FILE -u SSL_CERT_DIR \
    "$PSQL" -X -v ON_ERROR_STOP=1 "$@" \
      -h "$PG_SERVER.postgres.database.azure.com" -p 5432 -U "$user" -d "$PG_DATABASE" 2>&1
  local rc=$? t1 a f="" prev=""
  t1="$(date +%s%3N)"
  # Fixed-format elapsed time on stderr (the job log, not the captured stream). Only the -f basename
  # is named, and the wrapper chooses those paths (its kitdir copies); no psql output is interpolated.
  for a in "$@"; do [ "$prev" != -f ] || f="$(basename -- "$a")"; prev="$a"; done
  case "$f" in *[!A-Za-z0-9@._-]*) f="file" ;; esac
  echo "psql call ${f:-inline} rc=$((rc)) elapsed_ms=$((t1 - t0))" >&2
  return "$rc"
}
# ADDENDUM-2: session timeouts for w3t-verify, validate-prechecks and d3 in dayB-post. A thin
# caller of run_psql (D2(a): never a fork), so the env -u list and the token handling are shared.
run_psql_ro() { run_psql --pgoptions-extra "$RO_SESSION_PGOPTIONS" "$@"; }

# Drop the "psql:<file>:<line>: " prefix psql puts on server messages under -f. Required-line
# and WARNING checks run on this stripped copy, never on the neutralized print.
# Session guard (Security P2-1): fixed query, fixed NO-GO text, exactly one guard row.
session_guard() {
  local g_out g_rc g_line g_sp_hex
  echo "== Session guard (superuser off, kit test mode off, read-only) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  set +e
  g_out="$(run_psql --short-timeouts -At -c "$SESSION_GUARD_SQL")"
  g_rc=$?
  set -e
  if [ "$g_rc" -ne 0 ]; then
    echo "##vso[task.logissue type=error]Session guard psql failed; stopped before any check. NO-GO." >&2; exit 1
  fi
  g_out="$(printf '%s\n' "$g_out" | grep -v -e '^$' || true)"
  if [ "$(grep -c . <<<"$g_out")" != 1 ] || [ "$(grep -c '^session_guard|' <<<"$g_out")" != 1 ]; then
    echo "##vso[task.logissue type=error]Session guard did not return exactly one guard row; stopped before any check. NO-GO." >&2; exit 1
  fi
  g_line="$g_out"
  # G-1: the whole line must match (anchored ERE; the only variable part is even-length lowercase hex).
  if ! grep -Eqx -- "$SESSION_GUARD_LINE_ERE" <<<"$g_line"; then
    echo "##vso[task.logissue type=error]Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO." >&2; exit 1
  fi
  g_sp_hex="${g_line#"$SESSION_GUARD_OK_FIELDS"}"
  if [ -n "$EXPECTED_SESSION_SEARCH_PATH" ] && [ "$g_line" != "$SESSION_GUARD_OK_FIELDS$(printf '%s' "$EXPECTED_SESSION_SEARCH_PATH" | od -An -tx1 -v | tr -d ' \n')" ]; then
    echo "##vso[task.logissue type=error]Session guard: search_path is not the expected value; stopped before any check. NO-GO." >&2; exit 1
  fi
  printf 'Session guard OK: is_superuser=off, arggon.check_ci unset/empty, read-only=on; session search_path=%s\n' \
    "$(printf '%b' "$(sed 's/../\\x&/g' <<<"$g_sp_hex")" | tr -c '[:print:]' '?')" | neutralize
}
session_guard

strip_prefix() { sed -E 's/^psql:[^[:space:]]+:[0-9]+: //'; }
# Security S4: $1 is always a fixed literal; never psql output or a variable.
nogo() { echo "##vso[task.logissue type=error]$1; NO-GO before W3." >&2; exit 1; }
cnt_fx() { grep -cFx -- "$1" <<<"$2" || true; }
# Day C (dayB-post) twin of nogo, same rules (S4): $1 is always a fixed literal. The suffix is a
# fixed literal chosen by the (already validated) phase: dayB-validate also runs on Day B.
NOGO_C_SUFFIX='NO-GO for Day C'
[ "$phase" != dayB-validate ] || NOGO_C_SUFFIX="NO-GO (dayB-validate $validate_stage)"
nogo_c() { echo "##vso[task.logissue type=error]$1; $NOGO_C_SUFFIX." >&2; exit 1; }
# validate-prechecks (byte copy of the 2135 kit file): no -v at all (the file reads none). $1 is the
# phase's fixed VB1c expectation (dayB: not created yet; dayC: PASS); never derived from the DB.
run_validate() {
  local v_raw v_rc v_n l va
  echo "== validate-prechecks ($1) on $PG_SERVER/$PG_DATABASE as $user (read-only)" | neutralize
  session_guard
  set +e; v_raw="$(run_psql_ro -f "$VALIDATE_COPY")"; v_rc=$?; set -e
  printf '%s\n' "$v_raw" | { grep -v -e '^$' || true; } | neutralize
  if [ "$v_rc" -ne 0 ]; then
    echo "validate-prechecks psql rc=$((v_rc))" | neutralize
    nogo_c "validate-prechecks psql exited non-zero"
  fi
  v_n="$(printf '%s\n' "$v_raw" | strip_prefix)"
  if grep -qE '^(ERROR|FATAL|PANIC):|WARNING:|^NOTICE:  FAIL |FAILED|^NOTICE:  INFO VA  ' <<<"$v_n"; then
    nogo_c "validate-prechecks printed WARNING, FAIL, ERROR or an unevaluated constraint"
  fi
  [ "$(cnt_fx ' pg_catalog, public, pg_temp' "$v_n")" = 1 ] || nogo_c "validate-prechecks did not log the pinned search_path exactly once"
  grep -qxE "NOTICE:  INFO V00 user=${PINNED_EXPECTED_MIGRATOR} now_utc=[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}Z" <<<"$v_n" \
    || nogo_c "validate-prechecks V00 is not the migrator"
  for l in 'NOTICE:  PASS C07 no invalid indexes' 'NOTICE:  PASS C08 no index builds in progress' \
           'NOTICE:  PASS C09 no long or idle-in-transaction sessions' \
           'NOTICE:  PASS VB1 every PaymentTransaction has a parent order with a StoreId' 'NOTICE:  PASS VB1b parent stores exist' \
           'NOTICE:  VALIDATE PRECHECK PASSED'; do
    [ "$(cnt_fx "$l" "$v_n")" = 1 ] || nogo_c "validate-prechecks required line missing or repeated"
  done
  # VB1c and VB2 are slot-dependent: at the W3 head (dayB) the #1036 column and the M55 receptor
  # columns are absent (INFO / not-created); at M57 (dayC, now dayB-post) both exist and must PASS.
  # A mismatched form is NO-GO, so a phase queued at the wrong slot cannot pass.
  if [ "$1" = dayB ]; then l='NOTICE:  INFO VB1c PaymentTransactions.StoreId not created yet (fill-trigger migration / M27 pending)'
  else l='NOTICE:  PASS VB1c StoreId column present and equals parent order StoreId on every row'; fi
  [ "$(cnt_fx "$l" "$v_n")" = 1 ] || nogo_c "validate-prechecks VB1c line is not the one this phase expects"
  [ "$(grep -c 'VB1c' <<<"$v_n" || true)" = 1 ] || nogo_c "validate-prechecks VB1c line is not the one this phase expects"
  if [ "$1" = dayB ]; then l='NOTICE:  PASS VB2 receptor columns not created yet: 0 violations by construction (all start NULL / 0)'
  else l='NOTICE:  PASS VB2 Stores satisfy all #1266 CHECKs'; fi
  [ "$(cnt_fx "$l" "$v_n")" = 1 ] || nogo_c "validate-prechecks VB2 line is not the one this phase expects"
  [ "$(grep -c 'VB2' <<<"$v_n" || true)" = 1 ] || nogo_c "validate-prechecks VB2 line is not the one this phase expects"
  # Part A: exactly the single 'none' line, or only 0-violation PASS lines (data-dependent names).
  va="$(grep -E '^NOTICE:  [A-Z]+ VA ' <<<"$v_n" || true)"
  if [ "$va" != 'NOTICE:  INFO VA no NOT VALID constraints present' ]; then
    if [ -z "$va" ] || grep -vqxE 'NOTICE:  PASS VA [^ ]+ on [^ ]+: 0 violations' <<<"$va"; then
      nogo_c "validate-prechecks Part A output is not all-zero"
    fi
  fi
  # The kit iterates the fixed W4 retention set; before W4 only the first table exists, after W4 all
  # four do, so the shape check accepts any of the kit's four names (an unknown table is still NO-GO).
  if grep -E '^NOTICE:  [A-Z]+ VB3' <<<"$v_n" | grep -vqxE 'NOTICE:  INFO VB3 (OperationalPurgeAuthorizations|PlatformSubscriptionInvoices|PlatformSubscriptionCreditNotes|SubscriptionConstancias) rows=[0-9]+ \(expected 0 before its VALIDATE on prod; Part A judges violations\)'; then
    nogo_c "validate-prechecks VB3 line has an unexpected shape"
  fi
  echo "validate-prechecks ($1) passed as $user" | neutralize
}

if [ "$phase" = dayA-post ]; then
  # Architect A1: the psql exit code is the primary stop (ON_ERROR_STOP; the kit raises on
  # any FAIL / MISSING / EXTRA); the greps below are defense in depth.
  set +e
  post_out="$(run_psql -v phase=dayA -v migrator="$EXPECTED_MIGRATOR" -v api_login="$EXPECTED_API_LOGIN" -f "$POST_COPY")"
  post_rc=$?
  set -e
  post_out="$(printf '%s\n' "$post_out" | grep -v -e '^$' || true)"
  printf '%s\n' "$post_out" | neutralize
  if [ "$post_rc" -ne 0 ]; then
    echo "release-postchecks psql rc=$((post_rc))" | neutralize
    nogo "release-postchecks dayA psql exited non-zero"
  fi
  post_n="$(printf '%s\n' "$post_out" | strip_prefix)"
  if grep -qE '^(ERROR|FATAL|PANIC):|^NOTICE:[[:space:]]+FAIL |FAILED' <<<"$post_n"; then
    nogo "release-postchecks dayA reported FAIL or ERROR"
  fi
  # Security S1/S2: the allowed WARNING must appear exactly once, as a whole line, and no
  # other line may carry "WARNING:" anywhere.
  [ "$(cnt_fx "$POST_DAYA_WARN_ALLOW" "$post_n")" = 1 ] || nogo "release-postchecks dayA: the expected option B WARNING did not appear exactly once"
  [ "$(grep -cF -- 'WARNING:' <<<"$post_n" || true)" = 1 ] || nogo "unexpected WARNING in release-postchecks dayA"
  [ "$(cnt_fx ' pg_catalog, public, pg_temp' "$post_n")" = 1 ] || nogo "release-postchecks dayA did not log the pinned search_path exactly once"
  grep -qEx "NOTICE:  INFO P00 phase=dayA user=${PINNED_EXPECTED_MIGRATOR} now_utc=[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}Z" <<<"$post_n" \
    || nogo "release-postchecks P00 is not phase=dayA as the migrator"
  # P01 rows=45 = 41 master rows + W1 (3) + W2 (1) (RELEASE-PLAN L13). Never loosen it on the day.
  grep -qFx 'NOTICE:  PASS P01 head=20261024180000_AddAppDbRole rows=45 (expected rows: dayA 45, dayB 99 if prod history == master)' <<<"$post_n" \
    || nogo "release-postchecks P01 is not the W2 head (20261024180000_AddAppDbRole) with 45 rows"
  grep -qFx 'NOTICE:  PASS P05 all public objects owned by migrator' <<<"$post_n" || nogo "release-postchecks did not print PASS P05 (owners)"
  grep -qFx 'NOTICE:  RELEASE POSTCHECK dayA PASSED' <<<"$post_n" || nogo "release-postchecks did not print RELEASE POSTCHECK dayA PASSED"
  echo "Release postchecks dayA passed as $user" | neutralize

  echo "== grant-assertions dayA on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  set +e
  ga_out="$(run_psql -v phase=dayA -v migrator="$EXPECTED_MIGRATOR" -f "$GA_COPY")"
  ga_rc=$?
  set -e
  ga_out="$(printf '%s\n' "$ga_out" | grep -v -e '^$' || true)"
  printf '%s\n' "$ga_out" | neutralize
  if [ "$ga_rc" -ne 0 ]; then
    echo "grant-assertions psql rc=$((ga_rc))" | neutralize
    nogo "grant-assertions dayA psql exited non-zero"
  fi
  ga_n="$(printf '%s\n' "$ga_out" | strip_prefix)"
  # Security S2: no WARNING is allowed in grant-assertions (not even the postchecks one).
  if grep -qF -- 'WARNING:' <<<"$ga_n" || grep -qE '^(ERROR|FATAL|PANIC):|FAILED' <<<"$ga_n"; then
    nogo "grant-assertions dayA printed WARNING, ERROR or FAILED"
  fi
  grep -qE '^ *(MISSING|EXTRA) *\|' <<<"$ga_n" && nogo "grant-assertions dayA listed MISSING or EXTRA rows"
  [ "$(cnt_fx ' pg_catalog, public, pg_temp' "$ga_n")" = 1 ] || nogo "grant-assertions dayA did not log the pinned search_path exactly once"
  # Architect A2: the MISSING/EXTRA listing (grant-assertions.sql:25-393) is the kit's only result
  # set that can print (0 rows) (L19 and L400-766 are \gset, SHOW prints (1 row)). Anchor its
  # exact empty block (header, separator, (0 rows)) exactly once.
  [ "$(cnt_fx ' what | kind | obj | col | priv ' "$ga_n")" = 1 ] || nogo "grant-assertions dayA diff header is missing or repeated"
  [ "$(cnt_fx '(0 rows)' "$ga_n")" = 1 ] || nogo "grant-assertions dayA (0 rows) is missing or repeated"
  [ "$(grep -A2 -Fx -- ' what | kind | obj | col | priv ' <<<"$ga_n")" = "$(printf '%s\n%s\n%s' ' what | kind | obj | col | priv ' '------+------+-----+-----+------' '(0 rows)')" ] \
    || nogo "grant-assertions dayA diff block is not the empty block"
  if ! { grep -qFx '(0 rows)' <<<"$ga_n" && grep -qFx 'GRANT ASSERTIONS PASSED' <<<"$ga_n"; }; then
    nogo "grant-assertions dayA did not print (0 rows) and GRANT ASSERTIONS PASSED"
  fi
  echo "Grant assertions dayA passed as $user" | neutralize
elif [ "$phase" = dayB-post ]; then
  # ---- Day C (after W4/M57): RELEASE-PLAN L325 #1291 hard stop, plus GA dayB (L16/L477) ----
  # Order (GA header: "BEFORE check-app-role"): grant-assertions dayB, check-app-role, postchecks dayB.
  # Identity: the plain migrator, -v migrator only (no -v admin_set_role / api_login / db_scripts_login).
  # The WARNING allowlist is EMPTY on all three streams (the dayA-post line is NO-GO here).
  # Security S4: every nogo_c argument is a fixed literal; required lines are matched on the
  # prefix-stripped raw copy, never on the neutralized print.
  dayc_sp() { # $1: fixed label; the rest: optional --pgoptions-extra pair for the next check's session
    local label="$1" o r; shift
    echo "SHOW search_path (before $label):" | neutralize
    [ "$#" -gt 0 ] || set -- --short-timeouts # P3-2; check-app-role's SHOW uses its own 60s session
    set +e; o="$(run_psql "$@" -At -c 'SHOW search_path')"; r=$?; set -e
    printf '%s\n' "$o" | neutralize
    if [ "$r" -ne 0 ]; then nogo_c "SHOW search_path before a Day C check failed"; fi
  }
  dayc_common() { # $1: the prefix-stripped stream
    if grep -qF -- 'WARNING:' <<<"$1"; then nogo_c "a dayB-post stream printed a WARNING (the Day C WARNING allowlist is empty)"; fi
    if grep -qE '^(ERROR|FATAL|PANIC):|^NOTICE:[[:space:]]+FAIL |FAILED' <<<"$1"; then nogo_c "a dayB-post stream reported FAIL or ERROR"; fi
    if grep -qF -e 'option B exception EXPIRED' -e 'requires M57 in __EFMigrationsHistory (absent)' -e 'option B exception inert' <<<"$1"; then
      nogo_c "a dayB-post stream printed an option B STOP string (EXPIRED, M57 absent or inert)"
    fi
    if grep -qiF 'fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc' <<<"$1"; then nogo_c "a dayB-post stream names the migrator object id"; fi
    if grep -qE 'check_ci|check_test_' <<<"$1"; then nogo_c "a dayB-post stream shows Day C test mode settings"; fi
  }
  dayc_lines30() { # Security D3: exactly 30 unique option B L-lines, each one of the 30 LALLOW lines
    local l
    l="$(grep -E 'option[[:space:]]+B[[:space:]]+L|L[0-9]+[[:space:]]+accepted' <<<"$1" || true)"
    [ "$(grep -c . <<<"$l" || true)" = 30 ] && [ "$(sort -u <<<"$l" | grep -c . || true)" = 30 ] \
      && [ -z "$(comm -23 <(sort -u <<<"$l") <(sort -u <<<"$LALLOW_SET"))" ]
  }
  dayc_scan_stream() { # $1 raw file, $2 psql rc, $3 the dayc_scan label (fixed); STOP exits the subshell only
    local r
    set +e
    ( dayc_scan "$1" "$2" "$3" ) 2>&1 | neutralize
    r=${PIPESTATUS[0]}
    set -e
    return "$r"
  }
  OPT_HDR='NOTICE:  strict DEFINER EXECUTE: option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291); expires at step 3 completion or Day C + 14 days, whichever is first (c_dayc_expiry 2026-11-26)'

  # 1) grant-assertions -v phase=dayB (hard stop; same contract as dayA-post, no WARNING).
  dayc_sp "grant-assertions dayB"
  echo "== grant-assertions dayB on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  session_guard
  set +e
  ga_out="$(run_psql -v phase=dayB -v migrator="$EXPECTED_MIGRATOR" -f "$GA_COPY")"
  ga_rc=$?
  set -e
  ga_out="$(printf '%s\n' "$ga_out" | grep -v -e '^$' || true)"
  printf '%s\n' "$ga_out" | neutralize
  if [ "$ga_rc" -ne 0 ]; then
    echo "grant-assertions psql rc=$((ga_rc))" | neutralize
    nogo_c "grant-assertions dayB psql exited non-zero"
  fi
  ga_n="$(printf '%s\n' "$ga_out" | strip_prefix)"
  dayc_common "$ga_n"
  if grep -qE '^ *(MISSING|EXTRA) *\|' <<<"$ga_n"; then nogo_c "grant-assertions dayB listed MISSING or EXTRA rows"; fi
  [ "$(cnt_fx ' pg_catalog, public, pg_temp' "$ga_n")" = 1 ] || nogo_c "grant-assertions dayB did not log the pinned search_path exactly once"
  [ "$(cnt_fx ' what | kind | obj | col | priv ' "$ga_n")" = 1 ] || nogo_c "grant-assertions dayB diff header is missing or repeated"
  [ "$(cnt_fx '(0 rows)' "$ga_n")" = 1 ] || nogo_c "grant-assertions dayB (0 rows) is missing or repeated"
  [ "$(grep -A2 -Fx -- ' what | kind | obj | col | priv ' <<<"$ga_n")" = "$(printf '%s\n%s\n%s' ' what | kind | obj | col | priv ' '------+------+-----+-----+------' '(0 rows)')" ] \
    || nogo_c "grant-assertions dayB diff block is not the empty block"
  if ! { grep -qFx '(0 rows)' <<<"$ga_n" && grep -qFx 'GRANT ASSERTIONS PASSED' <<<"$ga_n"; }; then
    nogo_c "grant-assertions dayB did not print (0 rows) and GRANT ASSERTIONS PASSED"
  fi
  echo "grant-assertions dayB output checks OK (session guard ran before it)" | neutralize

  # 2) check-app-role @3e4ad07a: read-only, timeouts and search_path at session level (D2).
  dayc_sp "check-app-role" --pgoptions-extra "$CAR_SESSION_PGOPTIONS"
  echo "== check-app-role @3e4ad07a (L325 hard stop) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  car_t0=$SECONDS
  session_guard
  set +e
  car_raw="$(run_psql --pgoptions-extra "$CAR_SESSION_PGOPTIONS" -v migrator="$EXPECTED_MIGRATOR" -f "$CAR_COPY")"
  car_rc=$?
  set -e
  echo "check-app-role took $((SECONDS - car_t0))s (statement_timeout=60s)" | neutralize
  printf '%s\n' "$car_raw" | { grep -v -e '^$' || true; } | neutralize
  printf '%s\n' "$car_raw" > "$kitdir/dayc-car.out"
  # The fence's scan runs regardless of the psql rc (Security P2-1).
  dayc_scan_stream "$kitdir/dayc-car.out" "$car_rc" "check-app-role" || nogo_c "dayc_scan stopped on the check-app-role stream"
  if [ "$car_rc" -ne 0 ]; then
    echo "check-app-role psql rc=$((car_rc))" | neutralize
    nogo_c "check-app-role psql exited non-zero"
  fi
  car_n="$(printf '%s\n' "$car_raw" | strip_prefix)"
  dayc_common "$car_n"
  [ "$(cnt_fx "$OPT_HDR" "$car_n")" = 1 ] || nogo_c "check-app-role did not print the option B accepted header exactly once"
  grep -qFx 'NOTICE:  R-D2 SECURITY DEFINER owner exception active: 10 of 10 named helpers owned by the LOGIN migrator "github-actions-arggonstores", temporary until the NOLOGIN owner D3' <<<"$car_n" \
    || nogo_c "check-app-role did not print the R-D2 10 of 10 line"
  grep -qFx "NOTICE:  app role check passed: arggon_app and its members own nothing in public; the only accepted ADMIN member is the named migrator's admin-only membership (\"github-actions-arggonstores\")" <<<"$car_n" \
    || nogo_c "check-app-role did not print app role check passed"
  echo "check-app-role output checks OK (option B lines checked after all three streams)" | neutralize

  # 3) release-postchecks -v phase=dayB (P07/P07x full), -v migrator only.
  dayc_sp "release-postchecks dayB"
  echo "== Release postchecks dayB (P07/P07x) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  session_guard
  set +e
  post_raw="$(run_psql -v migrator="$EXPECTED_MIGRATOR" -v phase=dayB -f "$POST_COPY")"
  post_rc=$?
  set -e
  printf '%s\n' "$post_raw" | { grep -v -e '^$' || true; } | neutralize
  printf '%s\n' "$post_raw" > "$kitdir/dayc-p07.out"
  dayc_scan_stream "$kitdir/dayc-p07.out" "$post_rc" "postchecks (P07)" || nogo_c "dayc_scan stopped on the postchecks (P07) stream"
  if [ "$post_rc" -ne 0 ]; then
    echo "release-postchecks psql rc=$((post_rc))" | neutralize
    nogo_c "release-postchecks dayB psql exited non-zero"
  fi
  post_n="$(printf '%s\n' "$post_raw" | strip_prefix)"
  dayc_common "$post_n"
  [ "$(cnt_fx ' pg_catalog, public, pg_temp' "$post_n")" = 1 ] || nogo_c "release-postchecks dayB did not log the pinned search_path exactly once"
  grep -qFx 'NOTICE:  PASS P01 head=20261110140000_RevokeNonAppDefinerExecute1291 rows=99 (expected rows: dayA 45, dayB 99 if prod history == master)' <<<"$post_n" \
    || nogo_c "release-postchecks P01 is not the M57 head with 99 rows"
  grep -qFx 'NOTICE:  PASS P05 all public objects owned by migrator' <<<"$post_n" || nogo_c "release-postchecks dayB did not print PASS P05 (owners)"
  grep -qFx 'NOTICE:  PASS P08 PaymentTransactions.StoreId NOT NULL, 0 nulls' <<<"$post_n" || nogo_c "release-postchecks dayB did not print PASS P08"
  grep -qFx 'NOTICE:  PASS P09 PUBLIC has no CREATE on schema public' <<<"$post_n" || nogo_c "release-postchecks dayB did not print PASS P09"
  grep -qFx 'NOTICE:  PASS P09m migrator keeps CREATE on public' <<<"$post_n" || nogo_c "release-postchecks dayB did not print PASS P09m"
  [ "$(cnt_fx "$OPT_HDR" "$post_n")" = 1 ] || nogo_c "release-postchecks dayB did not print the option B accepted header exactly once"
  grep -qFx 'NOTICE:  PASS P07x only arggon_app and the owner can EXECUTE the SECURITY DEFINER functions in public' <<<"$post_n" \
    || nogo_c "release-postchecks dayB did not print PASS P07x"
  grep -qFx 'NOTICE:  RELEASE POSTCHECK dayB PASSED' <<<"$post_n" || nogo_c "release-postchecks did not print RELEASE POSTCHECK dayB PASSED"
  echo "release-postchecks dayB output checks OK (option B lines and P00 identity checked next)" | neutralize

  # Session evidence, checked for all three streams before d3 and before any pass line (all
  # NO-GO). Grouped last so one log shows every content check above as well.
  # Security D3: exactly 30 unique option B L-lines per stream (CAR and P07), each a LALLOW line.
  dayc_lines30 "$car_n" || nogo_c "check-app-role did not print exactly the 30 unique option B L-lines"
  dayc_lines30 "$post_n" || nogo_c "release-postchecks dayB did not print exactly the 30 unique option B L-lines"
  # P00: phase=dayB as the migrator (fully anchored, the fence's re_p00).
  grep -qEx "NOTICE:  INFO P00 phase=dayB user=${PINNED_EXPECTED_MIGRATOR} now_utc=[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}Z" <<<"$post_n" \
    || nogo_c "release-postchecks P00 is not phase=dayB as the migrator"
  echo "Grant assertions dayB passed as $user" | neutralize
  echo "check-app-role (L325) passed as $user" | neutralize
  echo "Release postchecks dayB passed as $user" | neutralize

  # 4) validate-prechecks (VB1/VB1c, expected "PASS VB1c" AFTER W4/M27/M28). This was formerly
  # the second half of dayC-w3t-verify, where VB1c was unsatisfiable between W3T and M27
  # (2026-11-11 ADO 1571 false NO-GO). It runs here, after P08, so the post-M28 form is the gate.
  run_validate dayC
  # 5) d3-owner-checks (non-strict) after GA, check-app-role, postchecks and validate, compared
  # with the committed baseline. Order-independent counts: psql interleaves NOTICE (stderr) and result rows.
  echo "== d3-owner-checks (non-strict, vs committed baseline) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  echo "SHOW search_path (before d3-owner-checks):" | neutralize
  set +e; sp_out="$(run_psql_ro -At -c 'SHOW search_path')"; sp_rc=$?; set -e
  printf '%s\n' "$sp_out" | neutralize
  if [ "$sp_rc" -ne 0 ]; then nogo_c "SHOW search_path before d3-owner-checks failed"; fi
  session_guard
  set +e
  d3_raw="$(LC_ALL='' LC_MESSAGES=C run_psql_ro -v migrator="$EXPECTED_MIGRATOR" -v api_login="$D3_DAYB_POST_API_LOGIN" -f "$D3_COPY")"
  d3_rc=$?
  set -e
  printf '%s\n' "$d3_raw" | { grep -v -e '^$' || true; } | neutralize
  if [ "$d3_rc" -ne 0 ]; then
    echo "d3-owner-checks psql rc=$((d3_rc))" | neutralize
    nogo_c "d3-owner-checks psql exited non-zero"
  fi
  d3_n="$(printf '%s\n' "$d3_raw" | strip_prefix)"
  if grep -qE '^(WARNING|ERROR|FATAL|PANIC):|WARNING:| \| FAIL \| ' <<<"$d3_n"; then nogo_c "d3-owner-checks printed WARNING, ERROR or FAIL"; fi
  # rev1 P3-1 multiset compare (reference draft/proof/d3-baseline-compare.sh): blank lines dropped;
  # each shape matches exactly one line and is removed; the LC_ALL=C sorted rest equals the sorted
  # .exact byte for byte; 34 non-blank lines in total. Independent of stdout/stderr interleave.
  d3_n="$(grep -v -e '^$' <<<"$d3_n" || true)"
  [ "$(grep -c '' <<<"$d3_n")" = "$D3_DAYB_POST_LINES" ] || nogo_c "d3-owner-checks did not print exactly the baseline line count"
  d3_rest="$d3_n"
  while IFS= read -r re || [ -n "$re" ]; do
    [ "$(grep -cxE -- "$re" <<<"$d3_n" || true)" = 1 ] || nogo_c "d3-owner-checks differs from the committed baseline (shape line)"
    d3_rest="$(grep -vxE -- "$re" <<<"$d3_rest" || true)"
  done < "$D3_SHAPES_COPY"
  [ "$(LC_ALL=C sort <<<"$d3_rest")" = "$(LC_ALL=C sort "$D3_EXACT_COPY")" ] || nogo_c "d3-owner-checks differs from the committed baseline (exact lines)"
  echo "d3-owner-checks matched the committed baseline as $user" | neutralize
elif [ "$phase" = dayC-w3t-verify ]; then
  # ---- Day C, between W3T and W4 (RELEASE-PLAN L321/L323): ONLY w3t-verify ----
  # validate-prechecks/VB1c is NOT run here (unsatisfiable between W3T and M27); it runs in
  # dayB-post after W4/M28. Positional gate: no branching on the live head; a run at any other
  # head FAILs. No WARNING allowed.
  echo "== w3t-verify-1036 on $PG_SERVER/$PG_DATABASE as $user (read-only)" | neutralize
  session_guard
  set +e
  w_raw="$(run_psql_ro -v migrator="$EXPECTED_MIGRATOR" -f "$W3T_COPY")"
  w_rc=$?
  set -e
  printf '%s\n' "$w_raw" | { grep -v -e '^$' || true; } | neutralize
  if [ "$w_rc" -ne 0 ]; then
    echo "w3t-verify psql rc=$((w_rc))" | neutralize
    nogo_c "w3t-verify psql exited non-zero"
  fi
  w_n="$(printf '%s\n' "$w_raw" | strip_prefix)"
  if grep -qE '^(ERROR|FATAL|PANIC):|WARNING:|^NOTICE:  FAIL |FAILED' <<<"$w_n"; then nogo_c "w3t-verify printed WARNING, FAIL or ERROR"; fi
  [ "$(cnt_fx ' pg_catalog, public, pg_temp' "$w_n")" = 1 ] || nogo_c "w3t-verify did not log the pinned search_path exactly once"
  grep -qxE "NOTICE:  INFO W00 user=${PINNED_EXPECTED_MIGRATOR} now_utc=[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}Z" <<<"$w_n" \
    || nogo_c "w3t-verify W00 is not the migrator"
  [ "$(cnt_fx "$W3T_P01_LINE" "$w_n")" = 1 ] || nogo_c "w3t-verify W01 is not the W3T head with the pinned row count"
  grep -qxE "$W3T_W03B_ERE" <<<"$w_n" || nogo_c "w3t-verify W03b is not one of the two pinned body forms"
  for l in 'NOTICE:  PASS W02 trigger trg_payment_transactions_fill_store_id_1036 on public."PaymentTransactions" tgenabled=O tgtype=23 no WHEN, no column list, fn=public.payment_transactions_fill_store_id_1036()' \
           'NOTICE:  PASS W04 PaymentTransactions."StoreId" present, uuid, NULLable' \
           "$W3T_W03_LINE" \
           'NOTICE:  PASS W05 all public objects owned by migrator' \
           'NOTICE:  PASS W06 arggon_app exists, NOLOGIN, no elevated attrs' \
           'NOTICE:  PASS W07 migrator CREATE on public survives REVOKE FROM PUBLIC' \
           'NOTICE:  PASS W08 no prepared transactions' \
           'NOTICE:  PASS W09 all user triggers enabled' \
           'NOTICE:  PASS W10 migration advisory keys free' \
           'NOTICE:  W3T VERIFY PASSED'; do
    [ "$(cnt_fx "$l" "$w_n")" = 1 ] || nogo_c "w3t-verify required line missing or repeated"
  done
  [ "$(grep -c '^NOTICE:' <<<"$w_n" || true)" = 13 ] || nogo_c "w3t-verify printed unexpected NOTICE lines"
  echo "w3t-verify passed as $user" | neutralize
elif [ "$phase" = dayB-validate ]; then
  # ---- dayB-validate (validateStage is a closed, already-validated value; never derived from the DB) ----
  # 0) R-D8 / G-8 hard gate (Data condition 5 / PR-2). Read-only preview of the catalog rows
  #    created between the Day A wave and Day B, through the verified pinned copy before any other
  #    check. dayB-preW3: >0 is NO-GO before the history-head check (and before any go/no-go #1).
  #    dayB-postW3 / dayC-run0: INFO only; a non-zero count emits the single SucceededWithIssues
  #    notification literal and the run stays GO. No SQL or query output in any ##vso line.
  echo "== R-D8/G-8 preview ($validate_stage): catalog rows created after the Day A wave" | neutralize
  set +e; rd8_out="$(run_psql_ro -At -f "$RD8_COPY")"; rd8_rc=$?; set -e
  rd8_line="$(printf '%s\n' "$rd8_out" | grep -v -e '^$' || true)"
  rd8_n=""
  if [ "$rd8_rc" -eq 0 ] && [ "$(grep -c . <<<"$rd8_line")" = 1 ] && grep -Eqx -- "$RD8_LINE_ERE" <<<"$rd8_line"; then
    rd8_n="${rd8_line##*|}"
  fi
  # Verdict first (query error, no row, extra rows or any other shape = fail closed), then the log.
  printf 'R-D8 catalog preview (rc=%s, rows=%s): %s\n' "$((rd8_rc))" "${rd8_n:-unknown}" \
    "$(printf '%s' "$rd8_line" | head -c 200 | tr '\n' ' ' | tr -c '[:print:]' '?')" | neutralize || true
  if [ -z "$rd8_n" ]; then
    echo "##vso[task.logissue type=error]R-D8/G-8 catalog preview did not return exactly one rd8|catalog_rows|<n> line; stopped. NO-GO." >&2; exit 1
  fi
  if [ "$validate_stage" = dayB-preW3 ]; then
    if [ "$rd8_n" -gt 0 ]; then
      echo "##vso[task.logissue type=error]G-8/R-D8: catalog rows created after the Day A wave need AddCatalogOwnership.BackfillSql re-run as the migrator before W3. NO-GO." >&2; exit 1
    fi
    echo "R-D8/G-8 preview: 0 catalog rows created after the Day A wave; no AddCatalogOwnership.BackfillSql re-run needed" | neutralize
  else
    echo "R-D8/G-8 preview: $rd8_n catalog rows created after the Day A wave (INFO only at $validate_stage; never a GO/NO-GO verdict on the rows)" | neutralize
    if [ "$rd8_n" -gt 0 ]; then
      printf '%s\n' "$RD8_INFO_NOTICE"
    fi
  fi
  # 1) Exact history head for the stage (the session guard above already ran as the first db call).
  case "$validate_stage" in
    dayB-preW3) exp_head="head|$W2_HEAD_MIGRATION_ID|rows|$W2_HEAD_ROWS" ;;
    *) exp_head="head|$W3_TARGET_MIGRATION_ID|rows|$W3_TARGET_ROWS" ;; # dayB-postW3, dayC-run0
  esac
  echo "== validateStage=$validate_stage: migration history head must be exactly $exp_head" | neutralize
  set +e; h_out="$(run_psql_ro -At -c "$HISTORY_HEAD_SQL")"; h_rc=$?; set -e
  # Verdict first (query error, no row, extra rows or any difference = NO-GO), then the log line.
  h_ok=0
  if [ "$h_rc" -eq 0 ] && [ "$(grep -c '' <<<"$h_out")" = 1 ] && [ "$h_out" = "$exp_head" ]; then h_ok=1; fi
  printf 'history head query (rc=%s): %s\n' "$((h_rc))" "$(printf '%s' "$h_out" | head -c 400 | tr '\n' ' ' | tr -c '[:print:]' '?')" | neutralize || true
  if [ "$h_ok" != 1 ]; then
    echo "##vso[task.logissue type=error]validateStage does not match migration head; NO-GO." >&2; exit 1
  fi
  echo "validateStage $validate_stage matches the migration history head" | neutralize
  # 2) validate-prechecks: VB1c 'not created yet' is required in every stage (W3T, which creates
  #    PaymentTransactions.StoreId, is after all three; dayC-run0's head proves W3T is absent).
  run_validate dayB
  # 3) d3-owner-checks judged on S02/S05 only (same argv as dayB-post's d3), against the pinned shapes.
  echo "== d3-owner-checks S02/S05 (vs pinned shapes) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
  echo "SHOW search_path (before d3-owner-checks):" | neutralize
  set +e; sp_out="$(run_psql_ro -At -c 'SHOW search_path')"; sp_rc=$?; set -e
  printf '%s\n' "$sp_out" | neutralize
  if [ "$sp_rc" -ne 0 ]; then nogo_c "SHOW search_path before d3-owner-checks failed"; fi
  session_guard
  set +e
  d3_raw="$(LC_ALL='' LC_MESSAGES=C run_psql_ro -v migrator="$EXPECTED_MIGRATOR" -v api_login="$D3_DAYB_POST_API_LOGIN" -f "$D3_COPY")"
  d3_rc=$?
  set -e
  printf '%s\n' "$d3_raw" | { grep -v -e '^$' || true; } | neutralize
  d3_n="$(printf '%s\n' "$d3_raw" | strip_prefix)"
  if [ "$d3_rc" -ne 0 ]; then
    echo "d3-owner-checks psql rc=$((d3_rc))" | neutralize
    nogo_c "d3-owner-checks psql exited non-zero"
  fi
  if [ "$(grep -c '^NOTICE:  S02 ' <<<"$d3_n" || true)" != 1 ] || [ "$(grep -cxE -- "$D3_S02_ERE" <<<"$d3_n" || true)" != 1 ] \
     || [ "$(grep -c '^NOTICE:  S05 ' <<<"$d3_n" || true)" != 1 ] || [ "$(grep -cxE -- "$D3_S05_ERE" <<<"$d3_n" || true)" != 1 ]; then
    echo "##vso[task.logissue type=error]d3 S02/S05 pin mismatch; STOP, escalate to Data and Security" >&2; exit 1
  fi
  echo "d3 S02/S05 match the pinned shapes as $user" | neutralize
  echo "dayB-validate ($validate_stage) passed as $user" | neutralize
else
  set +e
  out="$(run_psql -v phase="$phase" -v migrator="$EXPECTED_MIGRATOR" -f "$SQL_COPY")"
  rc=$?
  set -e
  # Surface NOTICE lines; drop only the empty ones. Never print the token (psql does
  # not, and we neutralize ADO logging commands).
  out="$(printf '%s\n' "$out" | grep -v -e '^$' || true)"
  printf '%s\n' "$out" | neutralize
  if [ "$rc" -ne 0 ]; then
    echo "##vso[task.logissue type=error]Release precheck psql exited $rc; precheck stopped." >&2; exit 1
  fi
  # Security P3-2 (SIGPIPE under pipefail): read the captured output with here-strings, never
  # `printf ... | grep -q`. grep -q exits on the first match and can kill the writer with SIGPIPE;
  # with pipefail that surfaces as a spurious "did not print" NO-GO, and on the WARNING check it
  # would silently skip the stop. A here-string is a single command (trailing newline preserved).
  if grep -qE 'NOTICE:[[:space:]]+FAIL |^FAIL |FAIL C[0-9]' <<<"$out"; then
    echo "##vso[task.logissue type=error]Release precheck reported FAIL; precheck stopped." >&2; exit 1
  fi
  if ! grep -qF "PASS C02 running as migrator" <<<"$out"; then
    echo "##vso[task.logissue type=error]Release precheck did not print PASS C02 running as migrator; precheck stopped." >&2; exit 1
  fi
  if ! grep -qF "RELEASE PRECHECK ${phase} PASSED" <<<"$out"; then
    echo "##vso[task.logissue type=error]Release precheck did not print RELEASE PRECHECK ${phase} PASSED; precheck stopped." >&2; exit 1
  fi
  # L1: dayB GO requires the C14 lines (a missing column prints INFO C14 ... absent and must not pass).
  if [ "$phase" = dayB ]; then
    if ! grep -qF 'PASS C14 no duplicate (Provider,ProviderPaymentId)' <<<"$out"; then
      echo "##vso[task.logissue type=error]Release precheck dayB did not print PASS C14 no duplicate (Provider,ProviderPaymentId); precheck stopped." >&2; exit 1
    fi
    if ! grep -qF 'INFO C14b' <<<"$out"; then
      echo "##vso[task.logissue type=error]Release precheck dayB did not print INFO C14b; precheck stopped." >&2; exit 1
    fi
    if ! grep -qF 'INFO C14c' <<<"$out"; then
      echo "##vso[task.logissue type=error]Release precheck dayB did not print INFO C14c; precheck stopped." >&2; exit 1
    fi
  fi
  # Security S2: the dayA-post WARNING allowance never applies here; any WARNING is NO-GO.
  if grep -qF -- 'WARNING:' <<<"$(strip_prefix <<<"$out")"; then
    echo "##vso[task.logissue type=error]Release precheck printed a WARNING; precheck stopped." >&2; exit 1
  fi
  echo "Release precheck $phase passed as $user" | neutralize
fi

case "$phase" in
  dayB-post|dayC-w3t-verify|dayB-validate) exit 0 ;; # d3 ran vs the baseline / S02-S05, or is not part of the phase
esac
# d3-owner-checks: non-strict (no -v strict; the kit defaults strict to 0), dayA/dayB/dayA-post,
# after a passing release-prechecks (dayA/dayB) or postchecks + grant-assertions (dayA-post). Fail the job on a non-zero exit. Print Dnn lines as-is.
echo "== d3-owner-checks (non-strict) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
# Security final-gate P3: d3-owner-checks does not pin search_path itself; log the session value first.
echo "SHOW search_path (before d3-owner-checks):" | neutralize
set +e
sp_out="$(run_psql --short-timeouts -At -c 'SHOW search_path')"
sp_rc=$?
set -e
printf '%s\n' "$sp_out" | neutralize
[ "$sp_rc" -eq 0 ] || { echo "##vso[task.logissue type=error]SHOW search_path before d3-owner-checks failed; stopped." >&2; exit 1; }
set +e
d3_out="$(run_psql -v migrator="$EXPECTED_MIGRATOR" -v api_login="$EXPECTED_API_LOGIN" -f "$D3_COPY")"
d3_rc=$?
set -e
d3_out="$(printf '%s\n' "$d3_out" | grep -v -e '^$' || true)"
printf '%s\n' "$d3_out" | neutralize
if [ "$d3_rc" -ne 0 ]; then
  echo "##vso[task.logissue type=error]d3-owner-checks psql exited $d3_rc; precheck stopped." >&2; exit 1
fi
echo "d3-owner-checks passed (non-strict) as $user" | neutralize
