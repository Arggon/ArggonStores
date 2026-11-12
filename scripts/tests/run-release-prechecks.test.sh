#!/usr/bin/env bash
# Hermetic tests for scripts/deploy/run-release-prechecks.sh (read-only G7 kit precheck).
# Fake az and psql through the AZ/PSQL seams; no network, no database. Needs bash, base64, jq.
#   scripts/tests/run-release-prechecks.test.sh [repo-root]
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

# G-1 guard row builder: gl <super_off> <check_ci_empty> <read_only> <search_path>
gl() { printf 'session_guard|super_off=%s|check_ci_empty=%s|read_only=%s|search_path_hex=%s' "$1" "$2" "$3" "$(printf '%s' "$4" | od -An -tx1 -v | tr -d ' \n')"; }
GL_OK="$(gl true true true '"$user", public')"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
OID="fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc"
MARK="TOKxSECRETxMARK"
payload="$(printf '{"oid":"%s"}' "$OID" | base64 | tr -d '=\n' | tr '/+' '_-')"
TOKEN="eyJhbGciOiJSUzI1NiJ9.${payload}.${MARK}"
PASS_OUT=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  PASS C14 no duplicate (Provider,ProviderPaymentId)\nNOTICE:  INFO C14b PaymentTransactions with NULL ProviderPaymentId=0 (M05 gate: payment-id backfill must have run; Gonzalo sign-off)\nNOTICE:  INFO C14c UX_PaymentTransactions_Provider_ProviderPaymentId present=false\nNOTICE:  RELEASE PRECHECK dayB PASSED'
DAYA_OUT=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  RELEASE PRECHECK dayA PASSED'
D3_PASS=$'d3-owner-checks: strict 0\nNOTICE:  D01 tables | PASS | 0 non-migrator owners\nNOTICE:  D3 owner checks: ALL PASS (migrator github-actions-arggonstores, strict 0)'
# dayA-post fixtures: the healthy scratch PG16 replay of the 2135 kit after W2
# (release-postchecks dayA, then grant-assertions dayA), with psql's -f prefix.
PP='psql:/tmp/release-prechecks.Ab12Cd/release-postchecks.sql:562: '
WARN_LINE='WARNING:  strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL'
SP_TABLE=$'BEGIN\nSET\nSET\nSET\n         search_path         \n-----------------------------\n pg_catalog, public, pg_temp\n(1 row)\n'
post_fixture() { # $1 = the WARNING line(s) block (may be empty)
  printf '%s' "$SP_TABLE"
  printf '%s\n' "${PP}NOTICE:  INFO P00 phase=dayA user=github-actions-arggonstores now_utc=2026-11-10 22:52:43Z" \
    "${PP}NOTICE:  PASS P01 head=20261024180000_AddAppDbRole rows=45 (expected rows: dayA 45, dayB 99 if prod history == master)" \
    "${PP}NOTICE:  PASS P02 no invalid indexes" "${PP}NOTICE:  PASS P03 all constraints validated" \
    "${PP}NOTICE:  PASS P04 all user triggers enabled (1 user triggers)" \
    "${PP}NOTICE:  PASS P05 all public objects owned by migrator" \
    "${PP}NOTICE:  PASS P06 arggon_app NOLOGIN, no elevated attributes"
  [ -z "$1" ] || printf '%s\n' "$1"
  printf '%s\n' "${PP}NOTICE:  PASS P07x only arggon_app and the owner can EXECUTE the SECURITY DEFINER functions in public" \
    "${PP}NOTICE:  RELEASE POSTCHECK dayA PASSED" "DO" "ROLLBACK"
}
POST_PASS="$(post_fixture "${PP}${WARN_LINE}")"
GA_PASS="$(printf '%s' "$SP_TABLE"; printf '%s\n' '' ' what | kind | obj | col | priv ' '------+------+-----+-----+------' '(0 rows)' '' 'DO' 'GRANT ASSERTIONS PASSED' 'ROLLBACK')"
mkdir -p "$T/bin"
cat > "$T/bin/az" <<SH
#!/usr/bin/env bash
echo "az \$*" >> "\$LOG"
case "\$*" in
  "account get-access-token"*) [ "\${AZ_TOKEN_EXIT:-0}" = 0 ] || exit "\$AZ_TOKEN_EXIT"; echo "$TOKEN"; exit 0 ;;
  "postgres flexible-server microsoft-entra-admin list"*) case "\$*" in *"$OID"*) echo "\${ADMIN_NAME-github-actions-arggonstores}" ;; *) echo None ;; esac; exit 0 ;;
esac
exit 1
SH
cat > "$T/bin/psql" <<'SH'
#!/usr/bin/env bash
# The logged SHOW search_path before d3 (Security final-gate P3) does not count as a kit run.
case "$*" in
  *"-c SELECT 'session_guard|super_off='"*) echo "psql $*" >> "$LOG"
    echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGSSLROOTCERT=$PGSSLROOTCERT ENV_PGOPTIONS=$PGOPTIONS ENV_PGHOSTADDR=${PGHOSTADDR-<unset>} ENV_SSL_CERT_FILE=${SSL_CERT_FILE-<unset>} ENV_SSL_CERT_DIR=${SSL_CERT_DIR-<unset>}" >> "$LOG"
    # PR-2: GUARD_BAD_FROM=<n> makes the n-th and later guard calls report a superuser session.
    g=0; [ -f "$LOG.g" ] && g="$(cat "$LOG.g")"; g=$((g+1)); printf '%s\n' "$g" > "$LOG.g"
    if [ -n "${GUARD_BAD_FROM:-}" ] && [ "$g" -ge "$GUARD_BAD_FROM" ]; then printf '%s\n' 'session_guard|super_off=false|check_ci_empty=true|read_only=true|search_path_hex=222475736572222c207075626c6963'; exit 0; fi
    [ -z "${GUARD_OUT+x}" ] && printf '%s\n' 'session_guard|super_off=true|check_ci_empty=true|read_only=true|search_path_hex=222475736572222c207075626c6963' || { [ -z "$GUARD_OUT" ] || printf '%s\n' "$GUARD_OUT"; }
    exit "${GUARD_EXIT:-0}" ;;
  *"-c SELECT 'head|'"*) echo "psql $*" >> "$LOG"
    echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGSSLROOTCERT=$PGSSLROOTCERT ENV_PGOPTIONS=$PGOPTIONS ENV_PGHOSTADDR=${PGHOSTADDR-<unset>} ENV_SSL_CERT_FILE=${SSL_CERT_FILE-<unset>} ENV_SSL_CERT_DIR=${SSL_CERT_DIR-<unset>}" >> "$LOG"
    # PR-2 dayB-validate: the history-head query (HEAD_OUT, default the W2 head; HEAD_EXIT).
    [ -z "${HEAD_OUT+x}" ] && printf '%s\n' 'head|20261024180000_AddAppDbRole|rows|45' || { [ -z "$HEAD_OUT" ] || printf '%s\n' "$HEAD_OUT"; }
    exit "${HEAD_EXIT:-0}" ;;
  *"-c SHOW search_path"*) echo "psql $*" >> "$LOG"
    echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGSSLROOTCERT=$PGSSLROOTCERT ENV_PGOPTIONS=$PGOPTIONS ENV_PGHOSTADDR=${PGHOSTADDR-<unset>} ENV_SSL_CERT_FILE=${SSL_CERT_FILE-<unset>} ENV_SSL_CERT_DIR=${SSL_CERT_DIR-<unset>}" >> "$LOG"
    echo '"$user", public'; exit "${SHOW_EXIT:-0}" ;;
esac
n=0
[ -f "$LOG.n" ] && n="$(cat "$LOG.n")"
n=$((n+1))
printf '%s\n' "$n" > "$LOG.n"
echo "psql $*" >> "$LOG"
echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGSSLROOTCERT=$PGSSLROOTCERT ENV_PGOPTIONS=$PGOPTIONS ENV_PGHOSTADDR=${PGHOSTADDR-<unset>} ENV_SSL_CERT_FILE=${SSL_CERT_FILE-<unset>} ENV_SSL_CERT_DIR=${SSL_CERT_DIR-<unset>}" >> "$LOG"
echo "ENV_LC LC_ALL=${LC_ALL-<unset>} LC_MESSAGES=${LC_MESSAGES-<unset>}" >> "$LOG"
# dayA-post: route by the -f file (release-postchecks / grant-assertions); else the call order.
f=""; prev=""
for a in "$@"; do [ "$prev" = "-f" ] && f="$a"; prev="$a"; done
case "$f" in
  */check-app-role@3e4ad07a-strict-followup.sql) [ -z "${CAR_OUT:-}" ] || printf '%s\n' "$CAR_OUT"; exit "${CAR_EXIT:-0}" ;;
  */release-postchecks.sql) [ -z "${POST_OUT:-}" ] || printf '%s\n' "$POST_OUT"; exit "${POST_EXIT:-0}" ;;
  */grant-assertions.sql) [ -z "${GA_OUT:-}" ] || printf '%s\n' "$GA_OUT"; exit "${GA_EXIT:-0}" ;;
  */w3t-verify-1036.sql) [ -z "${W3T_OUT:-}" ] || printf '%s\n' "$W3T_OUT"; exit "${W3T_EXIT:-0}" ;;
  */validate-prechecks.sql) [ -z "${VAL_OUT:-}" ] || printf '%s\n' "$VAL_OUT"; exit "${VAL_EXIT:-0}" ;;
  # R-D8/G-8 catalog preview: default a clean 0-row line; RD8_OUT (empty = no row) and RD8_EXIT override.
  */rd8-catalog-preview.sql) [ -z "${RD8_OUT+x}" ] && printf '%s\n' 'rd8|catalog_rows|0' || { [ -z "$RD8_OUT" ] || printf '%s\n' "$RD8_OUT"; }; exit "${RD8_EXIT:-0}" ;;
  */d3-owner-checks.sql) if [ -n "${D3_OUT:-}" ]; then printf '%s\n' "$D3_OUT"; exit "${D3_EXIT:-0}"; fi ;;
esac
if [ "$n" -eq 1 ]; then
  [ -z "${PSQL_OUT:-}" ] || printf '%s\n' "$PSQL_OUT"
  exit "${PSQL_EXIT:-0}"
fi
[ -z "${PSQL_OUT2:-}" ] || printf '%s\n' "$PSQL_OUT2"
exit "${PSQL_EXIT2:-0}"
SH
chmod +x "$T/bin/"*
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; sed "s/$MARK/<TOKEN>/g; s/^/     /" "$T/out"; }
run() { : > "$T/log"; rm -f "$T/log.n" "$T/log.g"; (cd "${RUNROOT:-$ROOT}" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayB PSQL_OUT="$PASS_OUT" PSQL_OUT2="$D3_PASS" POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" "$@" scripts/deploy/run-release-prechecks.sh ${WARGS[@]+"${WARGS[@]}"}) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
check() { local name="$1" want="$2"; shift 2; local rc; rc="$(run "$@")"; local good=1
  [ "$rc" = "$want" ] || good=0
  [ -z "${MUST:-}" ] || grep -qE -- "$MUST" "$T/out" || good=0
  [ -z "${MUSTNOT:-}" ] || ! grep -qE -- "$MUSTNOT" "$T/out" || good=0
  [ $good = 1 ] && ok "$name" || ko "$name (exit $rc, want $want)"; MUST=""; MUSTNOT=""; }
no_leak() {
  if grep -v '^ENV_' "$T/log" | grep -q "$MARK"; then ko "$1: token in argv"; return; fi
  if grep -v 'task.setsecret' "$T/stdout" | grep -q "$MARK"; then ko "$1: token in output"; return; fi
  ok "$1: token not in argv or output"; }

MUST='Release precheck dayB passed' check "pinned kit dayB pass as the migrator" 0
no_leak "pass"
grep -q "ENV_PGPASSWORD=$TOKEN ENV_PGSSLMODE=verify-full ENV_PGSSLROOTCERT=system" "$T/log" && ok "token passed only via PGPASSWORD, sslmode=verify-full with system CA" || ko "PGPASSWORD/sslmode"
grep -q -- "-U github-actions-arggonstores -d stores" "$T/log" && ok "signs in as github-actions-arggonstores" || ko "user"
grep -q -- "-v phase=dayB" "$T/log" && grep -q -- "-v migrator=github-actions-arggonstores" "$T/log" && ok "psql is invoked with phase and migrator" || ko "psql argv"
pre_f="$(awk '{for(i=1;i<=NF;i++) if($i=="-f") print $(i+1)}' "$T/log" | grep 'release-prechecks\.sql$' | head -1)"
d3_f="$(awk '{for(i=1;i<=NF;i++) if($i=="-f") print $(i+1)}' "$T/log" | grep 'd3-owner-checks\.sql$' | head -1)"
pin_pre="$(awk '{print $1}' "$ROOT/scripts/db/release-prechecks.sha256")"
pin_d3="$(awk '{print $1}' "$ROOT/scripts/db/d3-owner-checks.sha256")"
if [ -n "$pre_f" ] && [ -n "$d3_f" ]   && [ "$pre_f" != "scripts/db/release-prechecks.sql" ]   && [ "$d3_f" != "scripts/db/d3-owner-checks.sql" ]   && [ "$(dirname "$pre_f")" = "$(dirname "$d3_f")" ]   && [[ "$pre_f" == *"/release-prechecks.sql" ]]   && [[ "$d3_f" == *"/d3-owner-checks.sql" ]]   && grep -qF "Kit pin OK: scripts/db/release-prechecks.sql matches scripts/db/release-prechecks.sha256 (verified copy sha256 $pin_pre)" "$T/out"   && grep -qF "Kit pin OK: scripts/db/d3-owner-checks.sql matches scripts/db/d3-owner-checks.sha256 (verified copy sha256 $pin_d3)" "$T/out"; then
  ok "psql runs the verified temp copies (sha matches the pins)"
else
  ko "verified copies ($pre_f, $d3_f)"
fi

grep -q "Kit pin OK: scripts/db/release-prechecks.sql" "$T/out" && grep -q "Kit pin OK: scripts/db/d3-owner-checks.sql" "$T/out" && ok "pin check passes before psql" || ko "pin OK log"
# d3 after a passing kit, both default dayB flags, non-strict.
grep -q -- "-v migrator=github-actions-arggonstores" "$T/log" && grep -q -- "-v api_login=api_identity-zte5gyclyjcfe" "$T/log" && grep -q -- "-f $d3_f" "$T/log" && ok "d3 runs after release-prechecks with migrator and api_login" || ko "d3 argv"
if awk '{for(i=1;i<=NF;i++) if($i=="-f" && $(i+1) ~ /d3-owner-checks\.sql$/) p=1} p' "$T/log" | grep -q -- '-v strict'; then ko "d3 must be non-strict (no -v strict)"; else ok "d3 is non-strict (no -v strict)"; fi
n_pgopt="$(grep -c 'ENV_PGOPTIONS=-c default_transaction_read_only=on' "$T/log" || true)"
[ "$n_pgopt" = 4 ] && ok "PGOPTIONS=-c default_transaction_read_only=on on all psql runs (guard, kit, SHOW, d3)" || ko "PGOPTIONS ($n_pgopt, want 4)"
grep -q 'd3-owner-checks passed (non-strict)' "$T/out" && ok "d3 success is logged on dayB" || ko "d3 success log"

# Sha mismatch refuses before any token.
echo "0000000000000000000000000000000000000000000000000000000000000000  scripts/db/release-prechecks.sql" > "$T/bad.sha256"
MUST='does not match its sha256 pin' MUSTNOT='get-access-token' check "sha mismatch refuses before any token" 2 "PIN_FILE=$T/bad.sha256"
MUSTNOT="$MARK" check "sha mismatch prints no token" 2 "PIN_FILE=$T/bad.sha256"
# empty / missing pin
MUST='missing, unreadable or empty' MUSTNOT='get-access-token' check "empty pin refuses before any token" 2 "PIN_FILE=$T/missing.sha256"
echo "0000000000000000000000000000000000000000000000000000000000000000  scripts/db/d3-owner-checks.sql" > "$T/bad-d3.sha256"
MUST='d3-owner-checks.sql copy does not match its sha256 pin' MUSTNOT='get-access-token' check "d3 sha mismatch refuses before any token" 2 "D3_PIN_FILE=$T/bad-d3.sha256"
MUST='d3-owner-checks.sql sha256 pin is missing, unreadable or empty' MUSTNOT='get-access-token' check "empty d3 pin refuses before any token" 2 "D3_PIN_FILE=$T/missing-d3.sha256"

MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='get-access-token' check "invalid phase refuses before any token" 2 RELEASE_PRECHECKS_PHASE=dayC
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='##vso\[task.setvariable' check "phase injection is not echoed" 2 $'RELEASE_PRECHECKS_PHASE=dayB\n##vso[task.setvariable variable=X]1'

MUST='not the migrator' MUSTNOT='^psql ' check "token oid mismatch exits 3, no psql" 3 EXPECTED_MIGRATOR_OID=11111111-2222-3333-4444-555555555555
MUST='must run as the migrator' MUSTNOT='^psql ' check "wrong Entra admin name exits 3, no psql" 3 ADMIN_NAME=db_scripts_identity-zte5gyclyjcfe
MUST='Could not get an Entra token' MUSTNOT='^psql ' check "token failure exits 3, no psql" 3 AZ_TOKEN_EXIT=1
MUST='not a Microsoft Entra admin' MUSTNOT='^psql ' check "not an Entra admin exits 3" 3 ADMIN_NAME=None

FAIL_OUT=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  FAIL C14 1 duplicate (Provider,ProviderPaymentId) groups (M05 would fail)\nERROR:  RELEASE PRECHECK dayB FAILED: C14 dup ProviderPaymentId'
MUST='reported FAIL|psql exited' check "FAIL in the kit output fails the job" 1 "PSQL_OUT=$FAIL_OUT"
# Even a zero psql exit with FAIL text must not pass.
MUST='reported FAIL' check "FAIL text with psql exit 0 still fails" 1 PSQL_EXIT=0 "PSQL_OUT=$FAIL_OUT"
MUST='psql exited 7' check "non-zero psql exit fails the job" 1 PSQL_EXIT=7 "PSQL_OUT=NOTICE:  PASS C02 running as migrator"
MUST='did not print PASS C02' check "missing PASS C02 fails closed" 1 PSQL_EXIT=0 $'PSQL_OUT=NOTICE:  RELEASE PRECHECK dayB PASSED'
MUST='did not print RELEASE PRECHECK dayB PASSED' check "missing PASSED banner fails closed" 1 PSQL_EXIT=0 $'PSQL_OUT=NOTICE:  PASS C02 running as migrator'
# L1: dayB fails closed if any of the C14 GO lines is missing (column-absent is not a PASS).
ABSENT=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  INFO C14 PaymentTransactions.ProviderPaymentId column absent\nNOTICE:  RELEASE PRECHECK dayB PASSED'
MUST='did not print PASS C14 no duplicate' MUSTNOT='-f .*/d3-owner-checks\.sql' check "dayB missing PASS C14 fails closed" 1 "PSQL_OUT=$ABSENT"
NO_B=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  PASS C14 no duplicate (Provider,ProviderPaymentId)\nNOTICE:  INFO C14c UX_PaymentTransactions_Provider_ProviderPaymentId present=false\nNOTICE:  RELEASE PRECHECK dayB PASSED'
MUST='did not print INFO C14b' MUSTNOT='-f .*/d3-owner-checks\.sql' check "dayB missing INFO C14b fails closed" 1 "PSQL_OUT=$NO_B"
NO_C=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  PASS C14 no duplicate (Provider,ProviderPaymentId)\nNOTICE:  INFO C14b PaymentTransactions with NULL ProviderPaymentId=0\nNOTICE:  RELEASE PRECHECK dayB PASSED'
MUST='did not print INFO C14c' MUSTNOT='-f .*/d3-owner-checks\.sql' check "dayB missing INFO C14c fails closed" 1 "PSQL_OUT=$NO_C"
MUST='d3-owner-checks psql exited 3' check "d3 non-zero exit fails the job" 1 PSQL_EXIT2=3 $'PSQL_OUT2=NOTICE:  D01 tables | FAIL | 1\nERROR:  D3 owner checks FAILED'
MUST='Release precheck dayA passed' check "pinned kit dayA pass runs d3 in both phases" 0 RELEASE_PRECHECKS_PHASE=dayA "PSQL_OUT=$DAYA_OUT"
grep -q -- "-v phase=dayA" "$T/log" && grep -q -- "d3-owner-checks.sql" "$T/log" && grep -q 'd3-owner-checks passed (non-strict)' "$T/out" && ok "dayA also runs d3 non-strict" || ko "dayA d3"
MUST='PG_SERVER is invalid' MUSTNOT='get-access-token' check "invalid PG_SERVER exits 2 before any token" 2 'PG_SERVER=x;y'
MUST='PG_DATABASE is invalid' MUSTNOT='get-access-token' check "invalid PG_DATABASE exits 2" 2 'PG_DATABASE=a b'
MUST='psql not found' check "missing psql exits 1" 1 PSQL=/nonexistent/psql
# Under TF_BUILD the AZ/PSQL seams are refused, so put the stubs on PATH under their real names.
run_ci() {
  : > "$T/log"; rm -f "$T/log.n" "$T/log.g"
  (cd "${RUNROOT:-$ROOT}" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log"     AZURE_RESOURCE_GROUP=ArggonStoresProd RELEASE_PRECHECKS_PHASE=dayB     PSQL_OUT="$PASS_OUT" PSQL_OUT2="$D3_PASS" POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" TF_BUILD=True "$@"     scripts/deploy/run-release-prechecks.sh ${WARGS[@]+"${WARGS[@]}"}) >"$T/stdout" 2>&1
  local rc=$?
  cat "$T/stdout" "$T/log" > "$T/out"
  echo $rc
}
rc="$(run_ci)"
[ "$rc" = 0 ] && grep -q 'Release precheck dayB passed' "$T/out" && ok "under ADO the token is masked" || ko "under ADO the token is masked (exit $rc)"
grep -q "task.setsecret]$TOKEN" "$T/stdout" && ok "setsecret for the token" || ko "setsecret"
no_leak "ado mask"
# Defense in depth: inherited PGHOSTADDR does not reach psql on a passing CI run (YAML pins it empty).
if grep -q 'ENV_PGHOSTADDR=<unset>' "$T/log"; then ok "PGHOSTADDR is unset in the psql child"; else ko "PGHOSTADDR reached psql"; fi

# Security P3-5: the token must reach psql's environment with its exact value, and
# must never appear in any argv (including /usr/bin/env). An env shim logs argv
# only; the assigned names must not be in the env -u list or this fails.
mkdir -p "$T/envbin"
cat > "$T/envbin/env" <<'SH'
#!/bin/bash
{
  printf 'ENV argv:'
  for a in "$@"; do
    printf ' %s' "$a"
  done
  printf '\n'
} >> "$LOG"
exec /usr/bin/env "$@"
SH
chmod +x "$T/envbin/env"
rc="$(run "PATH=$T/envbin:/usr/bin:/bin" SSL_CERT_FILE=/tmp/p36-evil-ca.pem SSL_CERT_DIR=/tmp/p36-evil-certs)"
if [ "$rc" != 0 ]; then
  ko "P3-5 env-shim run (exit $rc)"
elif ! grep -q '^ENV argv:' "$T/log"; then
  ko "P3-5: env shim did not log argv"
elif [ "$(grep -c '^ENV argv:' "$T/log")" != 4 ]; then
  ko "P3-5: expected env argv logs for all psql runs ($(grep -c '^ENV argv:' "$T/log"), want 4)"
elif ! grep -qF "ENV_PGPASSWORD=$TOKEN ENV_PGSSLMODE=verify-full ENV_PGSSLROOTCERT=system" "$T/log"; then
  ko "P3-5: token did not reach psql environment with exact value"
elif grep '^ENV argv:' "$T/log" | grep -qF "$MARK"; then
  ko "P3-5: token appears in env argv"
elif grep -v -e '^ENV_' -e '^ENV argv:' "$T/log" | grep -qF "$MARK"; then
  ko "P3-5: token appears in argv"
else
  ok "P3-5: exact token in psql environment, never in any argv"
fi
n_ssl="$(grep -c 'ENV_SSL_CERT_FILE=<unset> ENV_SSL_CERT_DIR=<unset>' "$T/log" || true)"
if [ "$n_ssl" = 4 ] && ! grep -qF '/tmp/p36-evil' "$T/log"; then
  ok "SSL_CERT_FILE/SSL_CERT_DIR do not reach psql"
else
  ko "SSL_CERT_FILE/SSL_CERT_DIR reached psql (n=$n_ssl, want 4 unset)"
fi

# Security P3-1: any non-default overridable setting is refused when TF_BUILD is set, before a token is fetched.
# run_ci puts stubs on PATH as az/psql and does not set the AZ/PSQL seams.
check_ci() {
  local name="$1" want="$2"; shift 2
  local rc; rc="$(run_ci "$@")"
  local good=1
  [ "$rc" = "$want" ] || good=0
  [ -z "${MUST:-}" ] || grep -qE -- "$MUST" "$T/out" || good=0
  [ -z "${MUSTNOT:-}" ] || ! grep -qE -- "$MUSTNOT" "$T/out" || good=0
  [ $good = 1 ] && ok "$name" || ko "$name (exit $rc, want $want)"
  MUST=""; MUSTNOT=""
}
MUST='PG_SERVER is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: PG_SERVER override is refused" 2 PG_SERVER=postgres-other-srv
MUST='PG_DATABASE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: PG_DATABASE override is refused" 2 PG_DATABASE=postgres
MUST='AZ is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: AZ override is refused" 2 "AZ=$T/bin/az"
MUST='PSQL is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: PSQL override is refused" 2 "PSQL=$T/bin/psql"
MUST='EXPECTED_MIGRATOR_OID is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: EXPECTED_MIGRATOR_OID override is refused" 2 EXPECTED_MIGRATOR_OID=d4b73e9d-0000-0000-0000-000000000000
MUST='EXPECTED_MIGRATOR is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: EXPECTED_MIGRATOR override is refused" 2 EXPECTED_MIGRATOR=api_identity-zte5gyclyjcfe
MUST='PIN_FILE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: PIN_FILE override is refused" 2 "PIN_FILE=$T/bad.sha256"
MUST='PGHOSTADDR is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: PGHOSTADDR override is refused" 2 PGHOSTADDR=203.0.113.9
MUST='PGSSLMODE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: PGSSLMODE override is refused" 2 PGSSLMODE=require
MUST='AZURE_RESOURCE_GROUP is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: AZURE_RESOURCE_GROUP override is refused" 2 AZURE_RESOURCE_GROUP=rg

# Security P3-2: a tampered copy (cp appends a byte after copying the kit) is refused before any token.
mkdir -p "$T/cpbin"
cat > "$T/cpbin/cp" <<'SH'
#!/usr/bin/env bash
/usr/bin/cp "$@"
dest="${!#}"
case "$dest" in
  *release-prechecks.sql) printf '\n-- tampered\n' >> "$dest" ;;
esac
SH
chmod +x "$T/cpbin/cp"
MUST='release-prechecks.sql copy does not match its sha256 pin' MUSTNOT='get-access-token'   check "tampered copy is refused before any token" 2 "PATH=$T/cpbin:/usr/bin:/bin"

# ---------------------------------------------------------------------------
# dayA-post (after W2, before W3): pinned 2135 kit release-postchecks dayA and
# grant-assertions dayA as hard stops, then d3 non-strict. Prechecks never run here.
fflag() { awk '{for(i=1;i<=NF;i++) if($i=="-f") print $(i+1)}' "$T/log"; }
DAP=(RELEASE_PRECHECKS_PHASE=dayA-post)
MUST='Release postchecks dayA passed' check "dayA-post: healthy postchecks + grant-assertions + d3 pass (rc 0)" 0 "${DAP[@]}"
no_leak "dayA-post pass"
grep -q 'Grant assertions dayA passed' "$T/out" && grep -q 'd3-owner-checks passed (non-strict)' "$T/out" \
  && ok "dayA-post: grant-assertions and d3 both ran and passed" || ko "dayA-post grant-assertions/d3 pass lines"
post_f="$(fflag | grep 'release-postchecks\.sql$' | head -1)"; ga_f="$(fflag | grep 'grant-assertions\.sql$' | head -1)"; d3a_f="$(fflag | grep 'd3-owner-checks\.sql$' | head -1)"
order="$(fflag | sed 's#.*/##' | tr '\n' ' ')"
[ "$order" = "release-postchecks.sql grant-assertions.sql d3-owner-checks.sql " ] \
  && ok "dayA-post: runs postchecks, then grant-assertions, then d3 (and no release-prechecks)" || ko "dayA-post order ($order)"
if [ -n "$post_f" ] && [ -n "$ga_f" ] && [ "$post_f" != scripts/db/release-postchecks.sql ] && [ "$ga_f" != scripts/db/grant-assertions.sql ] \
  && [ "$(dirname "$post_f")" = "$(dirname "$ga_f")" ] && [ "$(dirname "$post_f")" = "$(dirname "$d3a_f")" ] \
  && grep -qF "Kit pin OK: scripts/db/release-postchecks.sql matches scripts/db/release-postchecks.sha256 (verified copy sha256 51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880)" "$T/out" \
  && grep -qF "Kit pin OK: scripts/db/grant-assertions.sql matches scripts/db/grant-assertions.sha256 (verified copy sha256 698430610062300fa2684a147323aff7128f5789583bed44130f87d3ec0d2b44)" "$T/out" \
  && ! grep -q 'Kit pin OK: scripts/db/release-prechecks.sql' "$T/out"; then
  ok "dayA-post: psql runs the verified temp copies of the 2135 kit files (release-prechecks not prepared)"
else
  ko "dayA-post verified copies ($post_f, $ga_f)"
fi
grep "^psql .*-f $post_f" "$T/log" | grep -q -- '-v phase=dayA -v migrator=github-actions-arggonstores -v api_login=api_identity-zte5gyclyjcfe -f' \
  && grep "^psql .*-f $ga_f" "$T/log" | grep -q -- '-v phase=dayA -v migrator=github-actions-arggonstores -f' \
  && ! grep "^psql .*-f $ga_f" "$T/log" | grep -q -- 'api_login' \
  && ok "dayA-post: postchecks get phase=dayA/migrator/api_login, grant-assertions phase=dayA/migrator" || ko "dayA-post psql argv"
if awk '{for(i=1;i<=NF;i++) if($i=="-f" && $(i+1) ~ /d3-owner-checks\.sql$/) p=1} p' "$T/log" | grep -q -- '-v strict'; then ko "dayA-post: d3 must be non-strict"; else ok "dayA-post: d3 still runs, non-strict"; fi
n_pgopt="$(grep -c 'ENV_PGOPTIONS=-c default_transaction_read_only=on' "$T/log" || true)"
[ "$n_pgopt" = 5 ] && ok "dayA-post: PGOPTIONS read-only on all five psql runs (guard, postchecks, GA, SHOW, d3)" || ko "dayA-post PGOPTIONS ($n_pgopt, want 5)"

# Phase scoping: postchecks and grant-assertions never run in dayA or dayB.
for ph in dayA dayB; do
  out_for=$([ "$ph" = dayA ] && printf '%s' "$DAYA_OUT" || printf '%s' "$PASS_OUT")
  rc="$(run RELEASE_PRECHECKS_PHASE=$ph "PSQL_OUT=$out_for")"
  if [ "$rc" = 0 ] && ! fflag | grep -qE 'release-postchecks\.sql$|grant-assertions\.sql$' && fflag | grep -q 'release-prechecks\.sql$' \
     && ! grep -qE 'Kit pin OK: scripts/db/(release-postchecks|grant-assertions)\.sql' "$T/out"; then
    ok "$ph: release-postchecks and grant-assertions are not prepared or run"
  else ko "$ph runs postchecks/grant-assertions (exit $rc)"; fi
done

# Architect A1 / Security S1: the allowed WARNING must appear exactly once, whole line.
MUST='did not appear exactly once' MUSTNOT='-f .*/grant-assertions\.sql' check "dayA-post: allowed WARNING absent (0) is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture '')"
MUST='did not appear exactly once' MUSTNOT='-f .*/grant-assertions\.sql' check "dayA-post: allowed WARNING twice (2) is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE}"$'\n'"${PP}${WARN_LINE}")"
MUST='unexpected WARNING in release-postchecks dayA' check "dayA-post: any other WARNING is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE}"$'\n'"${PP}WARNING:  something else")"
MUST='did not appear exactly once' check "dayA-post: one-space near-miss of the allowed WARNING is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}WARNING: ${WARN_LINE#WARNING:  }")"
MUST='unexpected WARNING' check "dayA-post: allowed WARNING with trailing text on another line form is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE}"$'\n'"${PP}${WARN_LINE} (x)")"
# Security S2: the same allowed line anywhere else still fails.
MUST='grant-assertions dayA printed WARNING' check "dayA-post: the allowed WARNING in grant-assertions output is NO-GO" 1 "${DAP[@]}" "GA_OUT=$GA_PASS"$'\n'"${PP}${WARN_LINE}"
MUST='Release precheck printed a WARNING' check "dayA precheck: the allowed WARNING is still NO-GO" 1 RELEASE_PRECHECKS_PHASE=dayA "PSQL_OUT=$DAYA_OUT"$'\n'"${PP}${WARN_LINE}"
MUST='Release precheck printed a WARNING' check "dayB precheck: the allowed WARNING is still NO-GO" 1 "PSQL_OUT=$PASS_OUT"$'\n'"${PP}${WARN_LINE}"
# The constant is the kit's RAISE WARNING text (repo copy, kit line 192), byte for byte.
kit_warn="$(grep -n "RAISE WARNING 'strict DEFINER EXECUTE: option B exception requires M57" "$ROOT/scripts/db/release-postchecks.sql" | sed -E "s/^([0-9]+):.*RAISE WARNING '([^']*)';.*/\1|\2/")"
const_warn="$(sed -n "s/^POST_DAYA_WARN_ALLOW='\(.*\)'$/\1/p" "$ROOT/scripts/deploy/run-release-prechecks.sh")"
[ "${kit_warn%%|*}" = 192 ] && [ "WARNING:  ${kit_warn#*|}" = "$const_warn" ] && [ "$const_warn" = "$WARN_LINE" ] \
  && ok "POST_DAYA_WARN_ALLOW is 'WARNING:  ' + the kit's RAISE WARNING text at release-postchecks.sql:192" || ko "POST_DAYA_WARN_ALLOW vs kit ($kit_warn)"

# Architect A1: psql rc is the primary stop; required lines are whole-line / anchored.
P01_FAIL=$'BEGIN\n'"${PP}NOTICE:  FAIL P01 head=20261024123007_AddWebhookRequeueGuards rows=44 expected=20261024180000_AddAppDbRole"$'\n'"${PP}ERROR:  RELEASE POSTCHECK dayA FAILED: P01 head"
MUST='release-postchecks dayA psql exited non-zero; NO-GO' MUSTNOT='-f .*/(grant-assertions|d3-owner-checks)\.sql' check "dayA-post: postchecks psql rc 3 (P01 not W2) is NO-GO, nothing else runs" 1 "${DAP[@]}" POST_EXIT=3 "POST_OUT=$P01_FAIL"
MUST='reported FAIL or ERROR' check "dayA-post: FAIL text with postchecks rc 0 is still NO-GO" 1 "${DAP[@]}" "POST_OUT=$POST_PASS"$'\n'"${PP}NOTICE:  FAIL P05 1 public objects not owned by migrator"
MUST='reported FAIL or ERROR' check "dayA-post: ERROR line with postchecks rc 0 is NO-GO" 1 "${DAP[@]}" "POST_OUT=$POST_PASS"$'\n'"${PP}ERROR:  boom"
MUST='P00 is not phase=dayA as the migrator' check "dayA-post: P00 for another user is NO-GO" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/user=github-actions-arggonstores/user=azure_pg_admin}"
MUST='P00 is not phase=dayA as the migrator' check "dayA-post: P00 phase=dayB is NO-GO" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/P00 phase=dayA/P00 phase=dayB}"
MUST='P00 is not phase=dayA as the migrator' check "dayA-post: P00 with trailing text is NO-GO (anchored)" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/22:52:43Z/22:52:43Z x}"
MUST='P01 is not the W2 head' check "dayA-post: P01 head other than W2 is NO-GO" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/head=20261024180000_AddAppDbRole/head=20261024123007_AddWebhookRequeueGuards}"
MUST='P01 is not the W2 head' check "dayA-post: P01 with a changed tail is NO-GO (anchored)" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/dayB 99 if prod history == master)/dayB 99 if prod history == master) x}"
MUST='did not print PASS P05' check "dayA-post: missing PASS P05 is NO-GO" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/PASS P05 all public objects owned by migrator/INFO P05 skipped}"
MUST='did not print RELEASE POSTCHECK dayA PASSED' check "dayA-post: missing RELEASE POSTCHECK dayA PASSED is NO-GO" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/RELEASE POSTCHECK dayA PASSED/RELEASE POSTCHECK dayA}"
MUST='release-postchecks dayA did not log the pinned search_path' check "dayA-post: postchecks without the pinned search_path line is NO-GO" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/ pg_catalog, public, pg_temp/ public, pg_catalog}"
MUST='did not appear exactly once' check "dayA-post: empty postchecks output (psql \\quit, rc 0) is NO-GO" 1 "${DAP[@]}" 'POST_OUT=set -v phase=dayA or -v phase=dayB'

# grant-assertions dayA: MISSING / EXTRA rows, rc 3, and the A2 final check.
GA_MISSING=$'BEGIN\nSET\nSET\nSET\n         search_path         \n-----------------------------\n pg_catalog, public, pg_temp\n(1 row)\n  what   | kind  |    obj     | col |  priv  \n---------+-------+------------+-----+--------\n MISSING | table | CashShifts |     | DELETE\n(1 row)\nGRANT ASSERTIONS FAILED:  1  differing entries (listed above)\npsql:/tmp/x/grant-assertions.sql:769: ERROR:  GRANT ASSERTIONS FAILED (see MISSING/EXTRA rows above)'
GA_EXTRA="${GA_MISSING/ MISSING | table | CashShifts |     | DELETE/ EXTRA   | table | Products   |     | TRUNCATE}"
MUST='grant-assertions dayA psql exited non-zero; NO-GO' MUSTNOT='-f .*/d3-owner-checks\.sql' check "dayA-post: grant-assertions rc 3 (MISSING) is NO-GO, d3 does not run" 1 "${DAP[@]}" GA_EXIT=3 "GA_OUT=$GA_MISSING"
MUST='grant-assertions dayA psql exited non-zero; NO-GO' check "dayA-post: grant-assertions rc 3 (EXTRA) is NO-GO" 1 "${DAP[@]}" GA_EXIT=3 "GA_OUT=$GA_EXTRA"
GA_ROWS_ONLY="${GA_PASS/(0 rows)/ MISSING | table | CashShifts |     | DELETE}"
MUST='listed MISSING or EXTRA rows' check "dayA-post: a MISSING row with grant-assertions rc 0 is still NO-GO" 1 "${DAP[@]}" "GA_OUT=$GA_ROWS_ONLY"$'\n(0 rows)'
MUST='listed MISSING or EXTRA rows' check "dayA-post: an EXTRA row with grant-assertions rc 0 is still NO-GO" 1 "${DAP[@]}" "GA_OUT=${GA_PASS/(0 rows)/ EXTRA | table | Products |     | TRUNCATE}"$'\n(0 rows)'
MUST='\(0 rows\) is missing or repeated' check "dayA-post: grant-assertions without (0 rows) is NO-GO" 1 "${DAP[@]}" "GA_OUT=${GA_PASS/(0 rows)/(1 row)}"
MUST='did not print \(0 rows\) and GRANT ASSERTIONS PASSED' check "dayA-post: grant-assertions without GRANT ASSERTIONS PASSED is NO-GO" 1 "${DAP[@]}" "GA_OUT=${GA_PASS/GRANT ASSERTIONS PASSED/DO}"
MUST='grant-assertions dayA did not (log the pinned search_path|print \(0 rows\))' MUSTNOT='-f .*/d3-owner-checks\.sql' check "dayA-post: empty grant-assertions output (psql \\quit, rc 0) is NO-GO" 1 "${DAP[@]}" 'GA_OUT=set -v phase=dayA or -v phase=dayB'
MUST='grant-assertions dayA did not log the pinned search_path' check "dayA-post: grant-assertions without the pinned search_path line is NO-GO" 1 "${DAP[@]}" "GA_OUT=${GA_PASS/ pg_catalog, public, pg_temp/}"
MUST='d3-owner-checks psql exited 3' check "dayA-post: d3 non-zero exit is NO-GO" 1 "${DAP[@]}" PSQL_EXIT2=3 $'PSQL_OUT2=NOTICE:  D01 tables | FAIL | 1\nERROR:  D3 owner checks FAILED'

# Security S4: SQL output is printed neutralized; NO-GO messages are fixed text.
INJ='##vso[task.setvariable variable=GO]true'
rc="$(run "${DAP[@]}" "POST_OUT=$POST_PASS"$'\n'"${PP}NOTICE:  INFO P10 $INJ")"
if [ "$rc" = 0 ] && grep -qF '#~#vso[task.setvariable variable=GO]true' "$T/stdout" && ! grep -qF "$INJ" "$T/stdout"; then
  ok "dayA-post (S4): a <hash><hash>vso line in postchecks output is neutralized in the log"
else ko "dayA-post S4 postchecks neutralize (exit $rc)"; fi
rc="$(run "${DAP[@]}" "GA_OUT=$GA_PASS"$'\n'"$INJ")"
if [ "$rc" = 0 ] && grep -qF '#~#vso[task.setvariable variable=GO]true' "$T/stdout" && ! grep -qF "$INJ" "$T/stdout"; then
  ok "dayA-post (S4): a <hash><hash>vso line in grant-assertions output is neutralized in the log"
else ko "dayA-post S4 grant-assertions neutralize (exit $rc)"; fi
rc="$(run "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE}"$'\n'"${PP}WARNING:  INJECTEDxTEXT $INJ")")"
if [ "$rc" = 1 ] && ! grep -qF "$INJ" "$T/stdout" && ! grep 'task.logissue' "$T/stdout" | grep -qF 'INJECTEDxTEXT' \
   && grep -qF '##vso[task.logissue type=error]unexpected WARNING in release-postchecks dayA; NO-GO before W3.' "$T/stdout"; then
  ok "dayA-post (S4): NO-GO message is fixed text (no psql output interpolated), injected <hash><hash>vso neutralized"
else ko "dayA-post S4 fixed message (exit $rc)"; fi

# Pins: .sha256 mismatch, empty pin, tampered copy -> exit 2 before any token.
echo "0000000000000000000000000000000000000000000000000000000000000000  scripts/db/release-postchecks.sql" > "$T/bad-post.sha256"
echo "0000000000000000000000000000000000000000000000000000000000000000  scripts/db/grant-assertions.sql" > "$T/bad-ga.sha256"
MUST='release-postchecks.sql copy does not match its sha256 pin' MUSTNOT='get-access-token|^psql ' check "dayA-post: postchecks sha mismatch exits 2 before any token" 2 "${DAP[@]}" "POST_PIN_FILE=$T/bad-post.sha256"
MUST='grant-assertions.sql copy does not match its sha256 pin' MUSTNOT='get-access-token|^psql ' check "dayA-post: grant-assertions sha mismatch exits 2 before any token" 2 "${DAP[@]}" "GA_PIN_FILE=$T/bad-ga.sha256"
MUST='release-postchecks.sql sha256 pin is missing' MUSTNOT='get-access-token' check "dayA-post: missing postchecks pin exits 2 before any token" 2 "${DAP[@]}" "POST_PIN_FILE=$T/missing-post.sha256"
MUST='grant-assertions.sql sha256 pin is missing' MUSTNOT='get-access-token' check "dayA-post: missing grant-assertions pin exits 2 before any token" 2 "${DAP[@]}" "GA_PIN_FILE=$T/missing-ga.sha256"
echo "51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880  scripts/db/grant-assertions.sql" > "$T/swap-post.sha256"
MUST='pin must be exactly one line naming scripts/db/release-postchecks.sql' MUSTNOT='get-access-token' check "dayA-post: a pin naming another path exits 2" 2 "${DAP[@]}" "POST_PIN_FILE=$T/swap-post.sha256"
cat > "$T/cpbin/cp" <<'SH'
#!/usr/bin/env bash
/usr/bin/cp "$@"
dest="${!#}"
case "$dest" in
  *"/${TAMPER:-none}") printf '\n-- tampered\n' >> "$dest" ;;
esac
SH
chmod +x "$T/cpbin/cp"
MUST='release-postchecks.sql copy does not match its sha256 pin' MUSTNOT='get-access-token' check "dayA-post: one changed byte in the postchecks copy exits 2 before any token" 2 "${DAP[@]}" "PATH=$T/cpbin:/usr/bin:/bin" TAMPER=release-postchecks.sql
MUST='grant-assertions.sql copy does not match its sha256 pin' MUSTNOT='get-access-token' check "dayA-post: one changed byte in the grant-assertions copy exits 2 before any token" 2 "${DAP[@]}" "PATH=$T/cpbin:/usr/bin:/bin" TAMPER=grant-assertions.sql

# Security S5: a pin-file-only edit (new .sql bytes plus a matching new .sha256) still exits 2,
# because the hard-coded 2135 shas do not move. Runs against a scratch copy of the repo files.
for which in release-postchecks grant-assertions; do
  R="$T/repo-$which"; rm -rf "$R"; mkdir -p "$R/scripts/deploy" "$R/scripts/db"
  cp "$ROOT/scripts/deploy/run-release-prechecks.sh" "$R/scripts/deploy/"
  cp "$ROOT"/scripts/db/*.sql "$ROOT"/scripts/db/*.sha256 "$R/scripts/db/"
  printf '\n-- edited\n' >> "$R/scripts/db/$which.sql"
  (cd "$R" && sha256sum "scripts/db/$which.sql" > "scripts/db/$which.sha256")
  : > "$T/log"; rm -f "$T/log.n" "$T/log.g"
  (cd "$R" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayA-post \
     POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" PSQL_OUT2="$D3_PASS" scripts/deploy/run-release-prechecks.sh ${WARGS[@]+"${WARGS[@]}"}) >"$T/stdout" 2>&1 && rc=0 || rc=$?
  cat "$T/stdout" "$T/log" > "$T/out"
  if [ "$rc" = 2 ] && grep -qF "Kit pin OK: scripts/db/$which.sql" "$T/out" && grep -qF "$which.sql is not the 2135 kit file; stopped." "$T/out" && ! grep -q 'get-access-token' "$T/out" && ! grep -q '^psql ' "$T/out"; then
    ok "dayA-post (S5): pin-file-only edit of $which (new .sql + new .sha256) exits 2, no token"
  else ko "dayA-post S5 $which (exit $rc)"; fi
done

# Exact-path checks (local seams) and TF_BUILD refuse_override for the four new pins.
MUST='POST_SQL_FILE must be scripts/db/release-postchecks.sql' MUSTNOT='get-access-token' check "POST_SQL_FILE other path exits 2" 2 "${DAP[@]}" POST_SQL_FILE=./scripts/db/release-postchecks.sql
MUST='GA_SQL_FILE must be scripts/db/grant-assertions.sql' MUSTNOT='get-access-token' check "GA_SQL_FILE other path exits 2" 2 "${DAP[@]}" GA_SQL_FILE=scripts/db/../db/grant-assertions.sql
MUST='POST_PIN_FILE is invalid' MUSTNOT='get-access-token' check "POST_PIN_FILE with .. exits 2" 2 "${DAP[@]}" POST_PIN_FILE=scripts/db/../db/release-postchecks.sha256
MUST='GA_PIN_FILE is invalid' MUSTNOT='get-access-token' check "GA_PIN_FILE with .. exits 2" 2 "${DAP[@]}" GA_PIN_FILE=scripts/../scripts/db/grant-assertions.sha256
rc="$(run_ci RELEASE_PRECHECKS_PHASE=dayA-post)"
[ "$rc" = 0 ] && grep -q 'Release postchecks dayA passed' "$T/out" && grep -q 'Grant assertions dayA passed' "$T/out" && ok "TF_BUILD: dayA-post passes with the pinned defaults" || ko "TF_BUILD dayA-post pass (exit $rc)"
no_leak "TF_BUILD dayA-post"
MUST='POST_SQL_FILE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: POST_SQL_FILE override is refused" 2 RELEASE_PRECHECKS_PHASE=dayA-post POST_SQL_FILE=scripts/db/release-prechecks.sql
MUST='POST_PIN_FILE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: POST_PIN_FILE override is refused" 2 RELEASE_PRECHECKS_PHASE=dayA-post "POST_PIN_FILE=$T/bad-post.sha256"
MUST='GA_SQL_FILE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: GA_SQL_FILE override is refused" 2 RELEASE_PRECHECKS_PHASE=dayA-post GA_SQL_FILE=scripts/db/d3-owner-checks.sql
MUST='GA_PIN_FILE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: GA_PIN_FILE override is refused" 2 RELEASE_PRECHECKS_PHASE=dayA-post "GA_PIN_FILE=$T/bad-ga.sha256"
MUST='GA_PIN_FILE is pinned for CI and was overridden' MUSTNOT='get-access-token' check_ci "TF_BUILD: a new-pin override is refused in dayB too" 2 "GA_PIN_FILE=$T/bad-ga.sha256"

# Security S3 (extends the P3-5 argv test above): both dayA-post psql calls get the exact
# token only via the PGPASSWORD prefix, never in any argv (env shim logs argv).
rc="$(run "${DAP[@]}" "PATH=$T/envbin:/usr/bin:/bin")"
n_env="$(grep -c '^ENV argv:' "$T/log" || true)"
n_tok="$(grep -cF "ENV_PGPASSWORD=$TOKEN ENV_PGSSLMODE=verify-full ENV_PGSSLROOTCERT=system" "$T/log" || true)"
envpost="$(grep '^ENV argv:' "$T/log" | grep -c 'release-postchecks\.sql' || true)"
envga="$(grep '^ENV argv:' "$T/log" | grep -c 'grant-assertions\.sql' || true)"
if [ "$rc" = 0 ] && [ "$n_env" = 5 ] && [ "$n_tok" = 5 ] && [ "$envpost" = 1 ] && [ "$envga" = 1 ] \
   && ! grep '^ENV argv:' "$T/log" | grep -qF "$MARK" && ! grep -v -e '^ENV_' -e '^ENV argv:' "$T/log" | grep -qF "$MARK"; then
  ok "dayA-post (S3): postchecks and grant-assertions (and d3) get the exact token only via PGPASSWORD, never argv"
else
  ko "dayA-post S3 (exit $rc, env argv $n_env, token env $n_tok, post $envpost, ga $envga)"
fi

# Architect A3: the repo copies are the 2135 kit bytes, matching the hard-coded pins and the .sha256 files.
pin_post_const="$(sed -n "s/^PINNED_POST_SHA='\([0-9a-f]\{64\}\)'$/\1/p" "$ROOT/scripts/deploy/run-release-prechecks.sh")"
pin_ga_const="$(sed -n "s/^PINNED_GA_SHA='\([0-9a-f]\{64\}\)'$/\1/p" "$ROOT/scripts/deploy/run-release-prechecks.sh")"
got_post="$(sha256sum "$ROOT/scripts/db/release-postchecks.sql" | awk '{print $1}')"
got_ga="$(sha256sum "$ROOT/scripts/db/grant-assertions.sql" | awk '{print $1}')"
[ -n "$pin_post_const" ] && [ "$got_post" = "$pin_post_const" ] && [ "$pin_post_const" = 51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880 ] \
  && [ "$(cat "$ROOT/scripts/db/release-postchecks.sha256")" = "$pin_post_const  scripts/db/release-postchecks.sql" ] \
  && ok "A3: sha256(scripts/db/release-postchecks.sql) == PINNED_POST_SHA == .sha256 pin (2135)" || ko "A3 postchecks sha ($got_post vs $pin_post_const)"
[ -n "$pin_ga_const" ] && [ "$got_ga" = "$pin_ga_const" ] && [ "$pin_ga_const" = 698430610062300fa2684a147323aff7128f5789583bed44130f87d3ec0d2b44 ] \
  && [ "$(cat "$ROOT/scripts/db/grant-assertions.sha256")" = "$pin_ga_const  scripts/db/grant-assertions.sql" ] \
  && ok "A3: sha256(scripts/db/grant-assertions.sql) == PINNED_GA_SHA == .sha256 pin (2135)" || ko "A3 grant-assertions sha ($got_ga vs $pin_ga_const)"

# FINAL-SPEC §4 extras.
MUST='did not appear exactly once' check "dayA-post (T-S2-NEAR): the allowed text with trailing text only is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE} x")"
MUST='P01 is not the W2 head' check "dayA-post (T-P01): P01 rows=44 is NO-GO (rows pinned at 45)" 1 "${DAP[@]}" "POST_OUT=${POST_PASS/rows=45 (expected/rows=44 (expected}"
MUST='search_path exactly once' check "dayA-post (T-SP): postchecks search_path line twice is NO-GO" 1 "${DAP[@]}" "POST_OUT=$POST_PASS"$'\n pg_catalog, public, pg_temp'
MUST='search_path exactly once' check "dayA-post (T-SP): grant-assertions search_path line twice is NO-GO" 1 "${DAP[@]}" "GA_OUT=$GA_PASS"$'\n pg_catalog, public, pg_temp'
MUST='\(0 rows\) is missing or repeated' check "dayA-post (T-GA-0ROWS-2): (0 rows) twice is NO-GO" 1 "${DAP[@]}" "GA_OUT=$GA_PASS"$'\n(0 rows)'
MUST='diff header is missing or repeated' check "dayA-post (T-GA-HDR): diff header missing is NO-GO" 1 "${DAP[@]}" "GA_OUT=${GA_PASS/ what | kind | obj | col | priv / what | kind | obj | col}"
MUST='diff block is not the empty block' check "dayA-post (T-GA-HDR): header/separator/(0 rows) not consecutive is NO-GO" 1 "${DAP[@]}" "GA_OUT=${GA_PASS/------+------+-----+-----+------/------+------+-----+-----+------$'\n'x}"
MUST='NO-GO before W3' check "dayA-post (T-VSO): <hash><hash>vso[task.complete] on a FAIL line is NO-GO" 1 "${DAP[@]}" "POST_OUT=$POST_PASS"$'\n'"${PP}NOTICE:  FAIL P02 ##vso[task.complete result=Succeeded]"
grep -qF '##vso[task.complete' "$T/stdout" && ko "T-VSO: raw <hash><hash>vso[task.complete reached the log" || ok "dayA-post (T-VSO): <hash><hash>vso[task.complete is neutralized in the log"
# T-FIXEDTEXT (S4): every nogo call takes a literal with no '$'.
nogo_calls="$(grep -oE 'nogo "[^"]*"' "$ROOT/scripts/deploy/run-release-prechecks.sh")"
[ "$(grep -c . <<<"$nogo_calls")" -ge 15 ] && ! grep -q '\$' <<<"$nogo_calls" && ! grep -qE 'nogo [^"]' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && ok "S4 (T-FIXEDTEXT): every nogo message is a fixed literal" || ko "S4: a nogo message is not a fixed literal"
# T-PIN-2LINE / T-SYMLINK.
printf '%s\n%s\n' "51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880  scripts/db/release-postchecks.sql" "51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880  scripts/db/release-postchecks.sql" > "$T/two-post.sha256"
MUST='pin must be exactly one line' MUSTNOT='get-access-token' check "dayA-post (T-PIN-2LINE): a two-line pin exits 2 before any token" 2 "${DAP[@]}" "POST_PIN_FILE=$T/two-post.sha256"
R="$T/repo-symlink"; rm -rf "$R"; mkdir -p "$R/scripts/deploy" "$R/scripts/db"
cp "$ROOT/scripts/deploy/run-release-prechecks.sh" "$R/scripts/deploy/"; cp "$ROOT"/scripts/db/*.sql "$ROOT"/scripts/db/*.sha256 "$R/scripts/db/"
mv "$R/scripts/db/grant-assertions.sql" "$R/ga-real.sql"; ln -s ../../ga-real.sql "$R/scripts/db/grant-assertions.sql"
: > "$T/log"; rm -f "$T/log.n" "$T/log.g"
(cd "$R" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayA-post scripts/deploy/run-release-prechecks.sh ${WARGS[@]+"${WARGS[@]}"}) >"$T/stdout" 2>&1 && rc=0 || rc=$?
[ "$rc" = 2 ] && grep -q 'grant-assertions.sql must not be a symlink' "$T/stdout" && ! grep -q 'get-access-token' "$T/log" \
  && ok "dayA-post (T-SYMLINK): a symlinked grant-assertions.sql exits 2 before any token" || ko "T-SYMLINK (exit $rc)"
# T-PHASE.
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='get-access-token' check "T-PHASE: 'dayA-post ' (trailing space) exits 2" 2 "RELEASE_PRECHECKS_PHASE=dayA-post "
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='##vso\[task.setvariable' check "T-PHASE: dayA-post + injected <hash><hash>vso is not echoed" 2 $'RELEASE_PRECHECKS_PHASE=dayA-post\n##vso[task.setvariable variable=X]1'
# T-A-ARGS / T-A-ORDER: no admin_set_role; SHOW search_path is logged right before d3.
rc="$(run "${DAP[@]}")"
seq_="$(grep '^psql ' "$T/log" | sed -E 's/.*-f [^ ]*\/([a-z0-9-]+\.sql).*/\1/; s/.*-c SHOW search_path.*/SHOW/; s/.*-c SELECT .session_guard.*/GUARD/; s/.*-c SELECT .head\|.*/HEAD/' | tr '\n' ' ')"
[ "$rc" = 0 ] && [ "$seq_" = "GUARD release-postchecks.sql grant-assertions.sql SHOW d3-owner-checks.sql " ] && ! grep -q 'admin_set_role' "$T/log" \
  && grep -q 'SHOW search_path (before d3-owner-checks):' "$T/out" \
  && ok "dayA-post (T-A-ORDER/ARGS): postchecks, GA, SHOW search_path, d3; no admin_set_role" || ko "T-A-ORDER ($seq_, exit $rc)"
MUST='SHOW search_path before d3-owner-checks failed' MUSTNOT='-f .*/d3-owner-checks\.sql' check "a failing SHOW search_path before d3 stops the run" 1 SHOW_EXIT=2

# ======================= dayB-post (Day C, after W4/M57) and dayC-w3t-verify =======================
# ADDENDUM-dayB-post (e2b3794) + ADDENDUM-2 (ff8c5d32). Fixtures: scripts/tests/fixtures/dayb-post/.
FX="$ROOT/scripts/tests/fixtures/dayb-post"
GA_B="$(cat "$FX/ga_dayb.txt")"; CAR_H="$(cat "$FX/car_healthy.txt")"
P07_ACC="$(cat "$FX/p07_accepted.txt")"; P07_PASS="$(cat "$FX/p07_pass.txt")"
D3_H="$(cat "$FX/d3_post_w4.txt")"; D3_H2="$(cat "$FX/d3_post_w4_rerun.txt")"
W3T_H="$(cat "$FX/w3t_healthy.txt")"; VAL_B="$(cat "$FX/validate_dayb.txt")"; VAL_C="$(cat "$FX/validate_dayc.txt")"
# Reconstructed 2026-11-11 ADO 1571 false NO-GO (pinned kit branches): W3T applied, M27 pending, the payment row
# has a NULL StoreId, so the post-M28 VB1c form FAILs. dayC-w3t-verify must NOT evaluate it.
VAL_1571="$(cat "$FX/validate_dayc_w3t_pending_fail.txt")"
DBP=(RELEASE_PRECHECKS_PHASE=dayB-post "GA_OUT=$GA_B" "CAR_OUT=$CAR_H" "POST_OUT=$P07_ACC" "D3_OUT=$D3_H" "VAL_OUT=$VAL_C")
DCV=(RELEASE_PRECHECKS_PHASE=dayC-w3t-verify "W3T_OUT=$W3T_H")
seq_of() { grep '^psql ' "$T/log" | sed -E 's/.*-f [^ ]*\/([A-Za-z0-9@._-]+\.sql).*/\1/; s/.*-c SHOW search_path.*/SHOW/; s/.*-c SELECT .session_guard.*/GUARD/; s/.*-c SELECT .head\|.*/HEAD/' | tr '\n' ' '; }

# --- dayB-post healthy (T-B-HEALTHY-ACC / -PASS), order, argv, PGOPTIONS ---
MUST='d3-owner-checks matched the committed baseline' check "dayB-post (T-B-HEALTHY-ACC): GA, check-app-role, postchecks (P07 ACCEPTED), d3 baseline pass (rc 0)" 0 "${DBP[@]}"
no_leak "dayB-post pass"
s_="$(seq_of)"
[ "$s_" = "GUARD SHOW GUARD grant-assertions.sql SHOW GUARD check-app-role@3e4ad07a-strict-followup.sql SHOW GUARD release-postchecks.sql GUARD validate-prechecks.sql SHOW GUARD d3-owner-checks.sql " ] \
  && ok "dayB-post: order guard, then SHOW + guard before GA, CAR, postchecks, then validate (guard), then d3 (no release-prechecks)" || ko "dayB-post order ($s_)"
MUST='d3-owner-checks matched the committed baseline' check "dayB-post (T-B-HEALTHY-PASS): P07 PASS form also passes" 0 "${DBP[@]}" "POST_OUT=$P07_PASS"
# T-D3-ARGV: exact argv of the d3 call; its SHOW search_path is the call right before it.
rc="$(run "${DBP[@]}")"
d3_line="$(grep -E '^psql .*-f [^ ]*/d3-owner-checks\.sql' "$T/log")"
kd="$(sed -E 's/.*-f ([^ ]*)\/d3-owner-checks\.sql.*/\1/' <<<"$d3_line")"
want_d3="psql -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -v api_login=api_identity-zte5gyclyjcfe -f $kd/d3-owner-checks.sql -h postgres-cl-arggonstores.postgres.database.azure.com -p 5432 -U github-actions-arggonstores -d stores"
[ "$rc" = 0 ] && [ "$(grep -c -- '-f [^ ]*/d3-owner-checks\.sql' "$T/log")" = 1 ] && [ "$d3_line" = "$want_d3" ] \
  && [ "$(grep '^psql ' "$T/log" | tail -3 | head -1 | grep -c -- '-c SHOW search_path')" = 1 ] \
  && [ "$(grep '^psql ' "$T/log" | tail -2 | head -1 | grep -c -- "-c SELECT 'session_guard|super_off='")" = 1 ] \
  && ok "dayB-post (T-D3-ARGV): d3 argv is exactly -v migrator + -v api_login (constant) + -f kitdir copy; SHOW then the session guard come right before" || ko "T-D3-ARGV ($d3_line)"
MUST='d3-owner-checks matched the committed baseline' check "dayB-post: EXPECTED_API_LOGIN override does not reach d3 (constant api_login)" 0 "${DBP[@]}" EXPECTED_API_LOGIN=other_login
grep -E -- '-f [^ ]*/d3-owner-checks\.sql' "$T/log" | grep -q -- '-v api_login=api_identity-zte5gyclyjcfe' && ok "dayB-post: d3 api_login stays the wrapper constant" || ko "d3 api_login constant"
rc="$(run "${DBP[@]}")"
n_ro="$(grep -c '^ENV_PGPASSWORD=.* ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ENV_PGHOSTADDR' "$T/log" || true)"
n_car="$(grep -c 'ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=60s -c lock_timeout=2s -c search_path=pg_catalog,public,pg_temp ENV_' "$T/log" || true)"
[ "$n_ro" = 11 ] && [ "$n_car" = 2 ] && ok "dayB-post (T-PGOPTS): d3, validate and the guards/SHOWs at 120s/2s; check-app-role + its SHOW at 60s with session search_path" || ko "dayB-post PGOPTIONS (ro $n_ro, car $n_car)"
grep -qE '^psql call d3-owner-checks\.sql rc=0 elapsed_ms=[0-9]+$' "$T/stdout" && grep -qE '^psql call grant-assertions\.sql rc=0 elapsed_ms=[0-9]+$' "$T/stdout" \
  && [ "$(grep -cE '^psql call (inline|[A-Za-z0-9@._-]+\.sql) rc=[0-9]+ elapsed_ms=[0-9]+$' "$T/stdout")" = 15 ] \
  && ok "dayB-post: elapsed time logged per psql call, fixed format (15 calls)" || ko "dayB-post elapsed log"
if grep -E '^psql .*-f [^ ]*/(grant-assertions|check-app-role@3e4ad07a-strict-followup|release-postchecks)\.sql' "$T/log" | grep -qE 'admin_set_role|api_login|db_scripts_login'; then
  ko "dayB-post (T-B-NO-ADMINSETROLE): GA/CAR/P07 argv carries admin_set_role/api_login/db_scripts_login"
else ok "dayB-post (T-B-NO-ADMINSETROLE): GA/CAR/P07 get -v migrator only"; fi
[ "$(grep -c '^psql ' "$T/log")" = 15 ] && ! grep -v '^ENV_' "$T/log" | grep -q "$MARK" && [ "$(grep -c "^ENV_PGPASSWORD=$TOKEN " "$T/log")" = 15 ] \
  && ok "dayB-post (T-B-ARGV): token in no argv of the 15 psql calls, only in PGPASSWORD" || ko "T-B-ARGV"

# --- d3 baseline (T-D3-BASE-OK / -NEG) ---
D3_REORD="$( { grep 'NOTICE:' <<<"$D3_H"; grep -v 'NOTICE:' <<<"$D3_H"; } )"
MUST='d3-owner-checks matched the committed baseline' check "dayB-post (T-D3-BASE-OK): rerun output (proof 34) matches" 0 "${DBP[@]}" "D3_OUT=$D3_H2"
MUST='d3-owner-checks matched the committed baseline' check "dayB-post (T-D3-BASE-OK): NOTICE/stdout interleave reordered still matches" 0 "${DBP[@]}" "D3_OUT=$D3_REORD"
MUST='differs from the committed baseline \(exact lines\)' check "dayB-post (T-D3-BASE-NEG): one exact line changed is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H/createrole=true, arggon_app/createrole=false, arggon_app}"
MUST='differs from the committed baseline \(shape line\)' check "dayB-post (T-D3-BASE-NEG): a shape detail containing | is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H/S01 api login in no pg_\* predefined role | PASS | none/S01 api login in no pg_* predefined role | PASS | none | x}"
MUST='printed WARNING, ERROR or FAIL' check "dayB-post (T-D3-BASE-NEG): D13 FAIL is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H/D13 api login not superuser\/azure_pg_admin | INFO/D13 api login not superuser/azure_pg_admin | FAIL}"
MUST='exactly the baseline line count' check "dayB-post (T-D3-BASE-NEG): a 22nd NOTICE is NO-GO" 1 "${DBP[@]}" "D3_OUT=$D3_H"$'\nNOTICE:  D99 extra | PASS | x'
MUST='exactly the baseline line count' check "dayB-post (T-D3-BASE-NEG rev1): one SET missing is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H/$'\nSET\n'/$'\n'}"
MUST='exactly the baseline line count' check "dayB-post (T-D3-BASE-NEG rev1): an extra SET is NO-GO" 1 "${DBP[@]}" "D3_OUT=$D3_H"$'\nSET'
MUST='differs from the committed baseline \(exact lines\)' check "dayB-post (T-D3-BASE-NEG rev1): SET replaced by RESET (count kept) is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H/$'\nSET\n'/$'\nRESET\n'}"
MUST='differs from the committed baseline \(exact lines\)' check "dayB-post (T-D3-BASE-NEG rev1): set_config row strict 1 is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H/| 0          |/| 1          |}"
MUST='differs from the committed baseline \(shape line\)' check "dayB-post (T-D3-BASE-NEG rev1): S05 with another owner is NO-GO" 1 "${DBP[@]}" "D3_OUT=$(sed -E 's/(S05 .*\(incl\. via membership\)) \| PASS \| none/\1 | INFO | owns via: azure_pg_admin, other_role/' <<<"$D3_H")"
MUST='differs from the committed baseline \(shape line\)' check "dayB-post (T-D3-BASE-NEG rev1): S02 PASS with a value is NO-GO" 1 "${DBP[@]}" "D3_OUT=$(sed -E 's/(SUPERUSER) \| PASS \| none/\1 | PASS | CREATEDB/' <<<"$D3_H")"
MUST='d3-owner-checks matched the committed baseline' check "dayB-post (T-D3-BASE-OK rev1): prod-like S02/S05 INFO values match" 0 "${DBP[@]}" "D3_OUT=$(sed -E 's/(SUPERUSER) \| PASS \| none/\1 | INFO | api_identity-zte5gyclyjcfe: CREATEROLE\/CREATEDB/; s/(S05 .*\(incl\. via membership\)) \| PASS \| none/\1 | INFO | owns via: azure_pg_admin/' <<<"$D3_H")"
MUST='d3-owner-checks matched the committed baseline' check "dayB-post (T-D3-BASE-OK rev1): timed run at M57 (proof 81) matches" 0 "${DBP[@]}" "D3_OUT=$(cat "$FX/d3_m57_timed.txt")"
rc="$(run "${DBP[@]}")"; grep -E -- '-f [^ ]*/d3-owner-checks\.sql' "$T/log" >/dev/null && [ "$rc" = 0 ] && grep -q '^ENV_LC .*LC_MESSAGES=C' "$T/log" && ok "dayB-post: d3 runs with LC_MESSAGES=C" || ko "d3 LC_MESSAGES"
MUST='exactly the baseline line count' check "dayB-post (T-D3-BASE-NEG): a duplicated exact line is NO-GO" 1 "${DBP[@]}" "D3_OUT=$D3_H"$'\nNOTICE:  D09 migrator CREATE on public | PASS | true | expected: true'
MUST='differs from the committed baseline' check "dayB-post (T-D3-BASE-NEG): strict 1 output is NO-GO" 1 "${DBP[@]}" "D3_OUT=${D3_H//strict 0/strict 1}"
MUST='d3-owner-checks psql exited non-zero' check "dayB-post: d3 psql rc 3 is NO-GO" 1 "${DBP[@]}" D3_EXIT=3
MUST='printed WARNING' check "dayB-post: a WARNING in d3 is NO-GO" 1 "${DBP[@]}" "D3_OUT=$D3_H"$'\n'"$WARN_LINE"
MUST='SHOW search_path before a Day C check failed' MUSTNOT='^psql .*-f ' check "dayB-post: a failing logged SHOW search_path stops the run before any check" 1 "${DBP[@]}" SHOW_EXIT=2

# Security P2-1 (relaxed): the guard is the FIRST database call of the run, and every psql call
# (guard, SHOW, kit/check files) keeps one read-only baseline: same -U/-h/-d/-p argv, same
# connection env, PGOPTIONS carrying default_transaction_read_only=on.
ro_baseline() {
  local ph="$1"; shift
  rc="$(run "$@")"
  awk '/^psql /' "$T/log" > "$T/argv"; awk '/^ENV_PGPASSWORD=/' "$T/log" > "$T/envs"
  local n; n="$(grep -c . "$T/argv")"
  head -1 "$T/argv" | grep -q -- "-c SELECT 'session_guard|super_off='" || { ko "$ph (T-RO-BASE): guard is not the first db call"; return; }
  [ "$(sed -E 's/.*(-h [^ ]+).*/\1/' "$T/argv" | sort -u | wc -l)" = 1 ] \
   && [ "$(grep -oE -- '-U [^ ]+' "$T/argv" | sort -u | wc -l)" = 1 ] && [ "$(grep -cE -- '-U [^ ]+' "$T/argv")" = "$n" ] \
   && [ "$(grep -oE -- '-d [^ ]+|dbname=[^ ]+' "$T/argv" | sort -u | wc -l)" -le 1 ] \
   && [ "$(grep -c . "$T/envs")" = "$n" ] \
   && [ "$(grep -c 'ENV_PGOPTIONS=[^ ]*.*default_transaction_read_only=on' "$T/envs")" = "$n" ] \
   && [ "$(sed -E 's/ENV_PGOPTIONS=.* ENV_PGHOSTADDR/ENV_PGHOSTADDR/' "$T/envs" | sort -u | wc -l)" = 1 ] \
   && [ "$rc" = 0 ] && [ "$n" -ge 3 ] \
   && ok "$ph (T-RO-BASE): guard first; all $n psql calls share -U/host/db/env and read-only PGOPTIONS" \
   || ko "$ph (T-RO-BASE): read-only baseline broken"
}
ro_baseline dayB-post "${DBP[@]}"
ro_baseline dayC-w3t-verify "${DCV[@]}"

# ===================== dayB-validate (validateStage, exact history head, VB1c, d3 S02/S05) =====================
W2H='head|20261024180000_AddAppDbRole|rows|45'
MIDH='head|20261102180000_HardenOperationalPurgeAuthorizationMint1003bAuth|rows|63'
W3H='head|20261103140000_AddWebhookEventsPlatformProviderReferenceUnique|rows|67'
# shellcheck disable=SC2034  # read indirectly (${!h}) by the stage x head matrix below
W3TH='head|20261103180000_AddPaymentTransactionStoreIdFillTrigger1036|rows|68'
DBV=(RELEASE_PRECHECKS_PHASE=dayB-validate "VAL_OUT=$VAL_B" "D3_OUT=$D3_H")
VS_NOGO='validateStage does not match migration head; NO-GO\.'
S0X_NOGO='d3 S02/S05 pin mismatch; STOP, escalate to Data and Security'
head_for() { case "$1" in dayB-preW3) echo "$W2H";; *) echo "$W3H";; esac; }
# argv / parameter refusal: exit 2 before the token
WARGS=()
MUST='validateStage is missing or invalid' MUSTNOT='get-access-token|^psql ' check "dayB-validate (T-VS-MISSING): no validateStage exits 2 before the token" 2 "${DBV[@]}"
for bad in notSet '' dayB-prew3 'dayB-preW3 ' dayC-run1 dayB-post; do
  WARGS=(--validate-stage "$bad")
  MUST='validateStage is missing or invalid' MUSTNOT='get-access-token|^psql ' check "dayB-validate (T-VS-INVALID): validateStage '$bad' exits 2 before the token" 2 "${DBV[@]}"
done
WARGS=(--stage dayB-preW3); MUST='usage: run-release-prechecks.sh' MUSTNOT='get-access-token' check "T-VS-ARGV: an unknown flag exits 2" 2 "${DBV[@]}"
WARGS=(--validate-stage); MUST='usage: run-release-prechecks.sh' MUSTNOT='get-access-token' check "T-VS-ARGV: a flag without a value exits 2" 2 "${DBV[@]}"
WARGS=(--validate-stage dayB-preW3 extra); MUST='usage: run-release-prechecks.sh' MUSTNOT='get-access-token' check "T-VS-ARGV: an extra argument exits 2" 2 "${DBV[@]}"
for ph in dayA dayB dayA-post dayB-post dayC-w3t-verify; do
  WARGS=(--validate-stage dayB-preW3)
  MUST='validateStage is only allowed with RELEASE_PRECHECKS_PHASE=dayB-validate' MUSTNOT='get-access-token' check "T-VS-OTHER: $ph refuses a validateStage" 2 RELEASE_PRECHECKS_PHASE=$ph
done
WARGS=(--validate-stage notSet); MUST='Release precheck dayB passed' check "T-VS-OTHER: dayB with the yml placeholder notSet runs unchanged" 0
WARGS=(--validate-stage notSet); MUST='d3-owner-checks matched the committed baseline' check "T-VS-OTHER: dayB-post with notSet runs unchanged" 0 "${DBP[@]}"
WARGS=()
# Stages x heads: only (preW3, W2), (postW3, W3 target), (run0, W3 target) pass.
for st in dayB-preW3 dayB-postW3 dayC-run0; do
  WARGS=(--validate-stage "$st")
  for h in W2H MIDH W3H W3TH; do
    want=1; { [ "$st" = dayB-preW3 ] && [ $h = W2H ]; } && want=0; { [ "$st" != dayB-preW3 ] && [ $h = W3H ]; } && want=0
    if [ $want = 0 ]; then MUST="dayB-validate \\($st\\) passed" check "dayB-validate (T-VS-HEAD): $st at $h passes" 0 "${DBV[@]}" "HEAD_OUT=${!h}"
    else MUST="$VS_NOGO" MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-VS-HEAD): $st at $h is NO-GO before validate" 1 "${DBV[@]}" "HEAD_OUT=${!h}"; fi
  done
  hh="$(head_for "$st")"; hid="${hh%|rows|*}"; hn="${hh##*|}"
  for wrong in "$hid|rows|$((hn-1))" "$hid|rows|$((hn+1))" "${hid}_x|rows|$hn" "${hh} " " $hh" "${hh}0" "$(sed 's/head|20/head|2/' <<<"$hh")" "$(tr 'A-Z' 'a-z' <<<"$hh")"; do
    MUST="$VS_NOGO" MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-VS-EXACT): $st refuses near-miss '$wrong'" 1 "${DBV[@]}" "HEAD_OUT=$wrong"
  done
  MUST="$VS_NOGO" MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayB-validate (T-VS-MISSING-TABLE): $st with no history table is NO-GO" 1 "${DBV[@]}" $'HEAD_OUT=psql:<stdin>:1: ERROR:  relation "public.__EFMigrationsHistory" does not exist' HEAD_EXIT=1
  MUST="$VS_NOGO" MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayB-validate (T-VS-QUERY-ERROR): $st with psql rc 2 (right line printed) is NO-GO" 1 "${DBV[@]}" "HEAD_OUT=$hh" HEAD_EXIT=2
  MUST="$VS_NOGO" MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayB-validate (T-VS-NOROW): $st with no row is NO-GO" 1 "${DBV[@]}" "HEAD_OUT="
  MUST="$VS_NOGO" MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayB-validate (T-VS-EXTRA-ROW): $st with an extra row is NO-GO" 1 "${DBV[@]}" "HEAD_OUT=$hh"$'\n'"$hh"
  # VB1c 'not created yet' is required in every stage; the Day C PASS form is NO-GO.
  MUST='VB1c line is not the one this phase expects; NO-GO \(dayB-validate '"$st"'\)' check "dayB-validate (T-BV-VB1c-SWAP): $st with the Day C VB1c PASS line is NO-GO" 1 "${DBV[@]}" "HEAD_OUT=$hh" "VAL_OUT=$VAL_C"
done
# The head constants are not overridable (no env seam): pointing an env var at the mid-W3 head changes nothing.
WARGS=(--validate-stage dayB-preW3)
MUST="$VS_NOGO" check "dayB-validate (T-VS-CONST): env W2_HEAD_MIGRATION_ID/W2_HEAD_ROWS do not move the expected head" 1 "${DBV[@]}" "HEAD_OUT=$MIDH" W2_HEAD_MIGRATION_ID=20261102180000_HardenOperationalPurgeAuthorizationMint1003bAuth W2_HEAD_ROWS=63
grep -qx "W2_HEAD_MIGRATION_ID='20261024180000_AddAppDbRole'" "$ROOT/scripts/deploy/run-release-prechecks.sh" && grep -qx 'W2_HEAD_ROWS=45' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && grep -qx "W3_TARGET_MIGRATION_ID='20261103140000_AddWebhookEventsPlatformProviderReferenceUnique'" "$ROOT/scripts/deploy/run-release-prechecks.sh" && grep -qx 'W3_TARGET_ROWS=67' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && grep -q 'inferred from master=41\|INFERRED from master=41' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && ! grep -nE '(W2_HEAD|W3_TARGET)[A-Z_]*="\$\{' "$ROOT/scripts/deploy/run-release-prechecks.sh" | grep -q . \
  && ok "T-VS-CONST: head ids and row counts are plain constants (45, 67) with the master=41 re-gate comment" || ko "T-VS-CONST constants"
# Healthy run: order and argv.
rc="$(run "${DBV[@]}")"
[ "$rc" = 0 ] && [ "$(seq_of)" = "GUARD rd8-catalog-preview.sql HEAD GUARD validate-prechecks.sql SHOW GUARD d3-owner-checks.sql " ] \
  && ok "dayB-validate (T-BV-ORDER): guard first, then the R-D8 preview, head, validate, d3 (each check after a guard)" || ko "dayB-validate order ($(seq_of))"
hl="$(grep "^psql .*-c SELECT 'head|'" "$T/log")"
[[ "$hl" == *"-At -c SELECT 'head|'||coalesce(max(\"MigrationId\"),'')||'|rows|'||count(*) FROM public.\"__EFMigrationsHistory\" "* ]] \
  && grep -A1 "^psql .*-c SELECT 'head|'" "$T/log" | grep -qF 'ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ' \
  && ok "dayB-validate (T-VS-SQL): one schema-qualified head|<id>|rows|<n> query through the read-only runner" || ko "head query argv"
d3a() { grep -E '^psql .*-f [^ ]*/d3-owner-checks\.sql' "$T/log" | sed -E 's#-f [^ ]*/d3-owner-checks\.sql#-f <kit>/d3-owner-checks.sql#'; grep -A2 -E '^psql .*-f [^ ]*/d3-owner-checks\.sql' "$T/log" | grep -E '^ENV_(PGOPTIONS|LC)' | sed -E 's/ENV_PGPASSWORD=[^ ]* //'; }
a_pre="$(d3a)"; WARGS=(--validate-stage dayB-postW3); run "${DBV[@]}" "HEAD_OUT=$W3H" >/dev/null || true; a_post="$(d3a)"
WARGS=(--validate-stage dayC-run0); run "${DBV[@]}" "HEAD_OUT=$W3H" >/dev/null || true; a_run0="$(d3a)"
WARGS=(); run "${DBP[@]}" >/dev/null || true; a_dbp="$(d3a)"
[ -n "$a_pre" ] && [ "$a_pre" = "$a_post" ] && [ "$a_pre" = "$a_run0" ] && [ "$a_pre" = "$a_dbp" ] && grep -q -- "-v migrator=github-actions-arggonstores -v api_login=api_identity-zte5gyclyjcfe -f <kit>/d3-owner-checks.sql" <<<"$a_pre" \
  && ok "dayB-validate (T-D3-ARGV-STAGES): d3 argv, PGOPTIONS and LC env identical across the 3 stages and dayB-post" || ko "d3 argv across stages"
# --- R-D8 / G-8 hard gate (Data condition 5 / PR-2): pinned read-only catalog-rows preview ---
RD8_NOGO='G-8/R-D8: catalog rows created after the Day A wave need AddCatalogOwnership\.BackfillSql re-run as the migrator before W3\. NO-GO\.'
RD8_BAD='R-D8/G-8 catalog preview did not return exactly one rd8\|catalog_rows\|<n> line; stopped\. NO-GO\.'
RD8_LIT='##vso[task.complete result=SucceededWithIssues;]'
WARGS=(--validate-stage dayB-preW3)
MUST='R-D8/G-8 preview: 0 catalog rows created after the Day A wave' check "dayB-validate (T-RD8-PRE-OK): preW3 with 0 catalog rows created after Day A passes the preview" 0 "${DBV[@]}"
MUST="$RD8_NOGO" MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-RD8-PRE): preW3 with catalog rows created after Day A is NO-GO before validate/d3" 1 "${DBV[@]}" 'RD8_OUT=rd8|catalog_rows|3'
MUST='R-D8 catalog preview \(rc=0, rows=3\)' MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-RD8-PRE): the count is logged before the preW3 NO-GO" 1 "${DBV[@]}" 'RD8_OUT=rd8|catalog_rows|3'
MUST="$RD8_NOGO" MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-RD8-PRE-ONE): preW3 with exactly one catalog row created after Day A is NO-GO before validate/d3" 1 "${DBV[@]}" 'RD8_OUT=rd8|catalog_rows|1'
for bad in '' 'rd8|catalog_rows|' 'rd8|catalog_rows|-1' 'rd8|catalog_rows|x' 'RD8|catalog_rows|1' 'rd8|catalog_rows|1 ' 'rd8|catalog_rows|1|x' $'rd8|catalog_rows|1\nrd8|catalog_rows|2'; do
  MUST="$RD8_BAD" MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-RD8-BAD): malformed preview output ${bad@Q} is NO-GO before validate/d3" 1 "${DBV[@]}" "RD8_OUT=$bad"
done
MUST="$RD8_BAD" MUSTNOT='-f [^ ]*/(validate-prechecks|d3-owner-checks)\.sql' check "dayB-validate (T-RD8-BAD): a failing preview query is NO-GO before validate/d3" 1 "${DBV[@]}" RD8_EXIT=3
# postW3 / run0: INFO only, a single SucceededWithIssues literal, still GO. Never a verdict on the rows.
for st in dayB-postW3 dayC-run0; do
  WARGS=(--validate-stage "$st")
  rc="$(run "${DBV[@]}" "HEAD_OUT=$W3H" 'RD8_OUT=rd8|catalog_rows|2')"
  if [ "$rc" = 0 ] && [ "$(grep -cF "$RD8_LIT" "$T/out")" = 1 ] && ! grep -qF 'task.logissue type=error' "$T/out" && grep -qF "dayB-validate ($st) passed" "$T/out"; then
    ok "dayB-validate (T-RD8-INFO): $st with rows>0 is INFO only (one SucceededWithIssues literal), never a row verdict"
  else ko "dayB-validate (T-RD8-INFO) $st (exit $rc)"; fi
  rc="$(run "${DBV[@]}" "HEAD_OUT=$W3H" 'RD8_OUT=rd8|catalog_rows|1')"
  if [ "$rc" = 0 ] && [ "$(grep -cF "$RD8_LIT" "$T/out")" = 1 ] && ! grep -qF 'task.logissue type=error' "$T/out" && grep -qF "dayB-validate ($st) passed" "$T/out"; then
    ok "dayB-validate (T-RD8-INFO-ONE): $st with exactly one catalog row is INFO only (one SucceededWithIssues literal), never a row verdict"
  else ko "dayB-validate (T-RD8-INFO-ONE) $st (exit $rc)"; fi
  rc="$(run "${DBV[@]}" "HEAD_OUT=$W3H" 'RD8_OUT=rd8|catalog_rows|0')"
  if [ "$rc" = 0 ] && ! grep -qF "$RD8_LIT" "$T/out" && grep -qF 'R-D8/G-8 preview: 0 catalog rows created after the Day A wave (INFO only' "$T/out"; then
    ok "dayB-validate (T-RD8-INFO): $st with 0 rows stays GO and emits no notification"
  else ko "dayB-validate (T-RD8-INFO-ZERO) $st (exit $rc)"; fi
done
WARGS=(--validate-stage dayB-preW3)
# Single literal / fixed-text static checks.
[ "$(grep -cF "$RD8_LIT" "$ROOT/scripts/deploy/run-release-prechecks.sh")" = 1 ] \
  && ok "T-RD8-LIT: exactly one SucceededWithIssues notification literal in the wrapper" || ko "T-RD8-LIT wrapper literal count"
grep -qF '##vso[task.logissue type=error]G-8/R-D8: catalog rows created after the Day A wave need AddCatalogOwnership.BackfillSql re-run as the migrator before W3. NO-GO.' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && ! grep -E '##vso\[.*\$\{?(rd8|RD8|MIGRATION|SQL)' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && ok "T-RD8-VSO: the R-D8 NO-GO is a fixed literal and no ##vso line interpolates R-D8 SQL or rows" || ko "T-RD8-VSO fixed text"
WARGS=()
# d3 S02/S05 only
WARGS=(--validate-stage dayB-preW3)
S02L="$(grep 'NOTICE:  S02 ' <<<"$D3_H")"; S05L="$(grep 'NOTICE:  S05 ' <<<"$D3_H")"
MUST='d3 S02/S05 match the pinned shapes' check "dayB-validate (T-S0X-OK): prod-like INFO forms of S02/S05 pass" 0 "${DBV[@]}" "D3_OUT=$(sed -e 's/| PASS | none | expected: none$/| X |/' <<<"$D3_H" | sed -e "s#^.*NOTICE:  S02 .*#${S02L%%| PASS*}| INFO | api_identity-zte5gyclyjcfe: CREATEROLE/CREATEDB | expected: none#" -e "s#^.*NOTICE:  S05 .*#${S05L%%| PASS*}| INFO | owns via: azure_pg_admin | expected: none#")"
MUST='d3 S02/S05 match the pinned shapes' check "dayB-validate (T-S0X-ONLY): a D07 detail drift (not S02/S05) does not change the verdict" 0 "${DBV[@]}" "D3_OUT=${D3_H/api CREATE=false/api CREATE=maybe}"
MUST="$S0X_NOGO" check "dayB-validate (T-S0X-NEG): S02 with an extra attribute" 1 "${DBV[@]}" "D3_OUT=${D3_H/$S02L/${S02L/| PASS | none |/| INFO | api_identity-zte5gyclyjcfe: CREATEROLE/CREATEDB/BYPASSRLS |}}"
MUST="$S0X_NOGO" check "dayB-validate (T-S0X-NEG): S02 PASS with a value" 1 "${DBV[@]}" "D3_OUT=${D3_H/$S02L/${S02L/| PASS | none |/| PASS | CREATEDB |}}"
MUST="$S0X_NOGO" check "dayB-validate (T-S0X-NEG): S05 with an extra owner" 1 "${DBV[@]}" "D3_OUT=${D3_H/$S05L/${S05L/| PASS | none |/| INFO | owns via: azure_pg_admin, other_role |}}"
MUST="$S0X_NOGO" check "dayB-validate (T-S0X-NEG): S02 missing" 1 "${DBV[@]}" "D3_OUT=$(grep -v 'NOTICE:  S02 ' <<<"$D3_H")"
MUST="$S0X_NOGO" check "dayB-validate (T-S0X-NEG): S05 duplicated" 1 "${DBV[@]}" "D3_OUT=$D3_H"$'\n'"$S05L"
MUST='d3-owner-checks psql exited non-zero; NO-GO \(dayB-validate dayB-preW3\)' check "dayB-validate (T-S0X-RC): d3 psql rc 3 is NO-GO" 1 "${DBV[@]}" D3_EXIT=3
MUST='validate-prechecks printed WARNING' MUSTNOT='-f [^ ]*/d3-owner-checks\.sql' check "dayB-validate (T-BV-WARN): a WARNING in validate is NO-GO before d3" 1 "${DBV[@]}" "VAL_OUT=$VAL_B"$'\nWARNING:  x'
MUST='Session guard: superuser' MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayB-validate: a superuser guard row (first call) is NO-GO before the head check" 1 "${DBV[@]}" "GUARD_OUT=$(gl false true true '"$user", public')"
MUST='Session guard: superuser' MUSTNOT='-f [^ ]*/d3-owner-checks\.sql' check "dayB-validate (P2-1): a superuser guard before d3 is NO-GO" 1 "${DBV[@]}" GUARD_BAD_FROM=3
WARGS=()
WARGS=(--validate-stage dayB-preW3); ro_baseline dayB-validate "${DBV[@]}"; WARGS=()
# CI: validateStage under TF_BUILD (same refusals).
MUST='validateStage is missing or invalid' MUSTNOT='get-access-token' check_ci "TF_BUILD: dayB-validate without validateStage exits 2" 2 RELEASE_PRECHECKS_PHASE=dayB-validate
grep -n 'nogo_c ' "$ROOT/scripts/deploy/run-release-prechecks.sh" | grep -v 'nogo_c "' | grep -vE '^[0-9]+:[[:space:]]*#|nogo_c\(\)' | grep -q . && ko "T-NOGO-TEXT dayB-validate literals" || ok "T-NOGO-TEXT: dayB-validate NO-GO texts are fixed literals"

# T-CALLS (PR-2 body, corrects #1312's stale body counts): exact psql call sequence per phase.
calls_for() { local ph="$1"; shift; run RELEASE_PRECHECKS_PHASE="$ph" "$@" >/dev/null; echo "$ph=$(grep -c '^psql ' "$T/log"): $(seq_of)"; }
{ calls_for dayA "PSQL_OUT=$DAYA_OUT"; calls_for dayB "PSQL_OUT=$PASS_OUT"; calls_for dayA-post; calls_for "${DBP[@]#RELEASE_PRECHECKS_PHASE=}"; calls_for "${DCV[@]#RELEASE_PRECHECKS_PHASE=}"; WARGS=(--validate-stage dayB-preW3); calls_for "${DBV[@]#RELEASE_PRECHECKS_PHASE=}"; WARGS=(); } > "$T/calls"
exp_calls='dayA=4: GUARD release-prechecks.sql SHOW d3-owner-checks.sql 
dayB=4: GUARD release-prechecks.sql SHOW d3-owner-checks.sql 
dayA-post=5: GUARD release-postchecks.sql grant-assertions.sql SHOW d3-owner-checks.sql 
dayB-post=15: GUARD SHOW GUARD grant-assertions.sql SHOW GUARD check-app-role@3e4ad07a-strict-followup.sql SHOW GUARD release-postchecks.sql GUARD validate-prechecks.sql SHOW GUARD d3-owner-checks.sql 
dayC-w3t-verify=3: GUARD GUARD w3t-verify-1036.sql 
dayB-validate=8: GUARD rd8-catalog-preview.sql HEAD GUARD validate-prechecks.sql SHOW GUARD d3-owner-checks.sql '
[ "$(cat "$T/calls")" = "$exp_calls" ] && ok "T-CALLS: exact psql call count and order per phase (dayA 4, dayB 4, dayA-post 5, dayB-post 15, dayC-w3t-verify 3, dayB-validate 8)" || ko "T-CALLS: $(tr '\n' '|' < "$T/calls")"

# Compare parity (Security): the wrapper's d3 verdict equals Data's reference compare
# (fixtures/dayb-post/d3-baseline-compare.ref.sh, sha ac495d75) on healthy and NO-GO outputs.
REF="$FX/d3-baseline-compare.ref.sh"
[ "$(sha256sum "$REF" | cut -d' ' -f1)" = ac495d75c539734801aa348106defe26e77447aec0e0e6d4384939dbc3af1d68 ] && ok "d3 reference compare is Data's ac495d75" || ko "d3 reference compare sha"
par_n=0; par_bad=0
for case_out in "$D3_H" "$D3_H2" "$D3_REORD" "$(cat "$FX/d3_m57_timed.txt")" "${D3_H/createrole=true, arggon_app/createrole=false, arggon_app}" "${D3_H/$'\nSET\n'/$'\n'}" "$D3_H"$'\nSET' "${D3_H/| 0          |/| 1          |}" \
    "$(sed -E 's/(S05 .*\(incl\. via membership\)) \| PASS \| none/\1 | INFO | owns via: azure_pg_admin, other_role/' <<<"$D3_H")" "$(sed -E 's/(SUPERUSER) \| PASS \| none/\1 | PASS | CREATEDB/' <<<"$D3_H")" "$D3_H"$'\nNOTICE:  D99 extra | PASS | x'; do
  sed -E 's/^psql:[^[:space:]]+:[0-9]+: //' <<<"$case_out" > "$T/d3case"
  ref="$({ EX="$ROOT/scripts/db/dayc/d3-owner-checks.dayB-post.exact" SH="$ROOT/scripts/db/dayc/d3-owner-checks.dayB-post.shapes" bash "$REF" "$T/d3case" || true; } | tail -1)"  # the reference exits non-zero on MISMATCH (set -e/pipefail safe)
  rc="$(run "${DBP[@]}" "D3_OUT=$case_out")"
  par_n=$((par_n+1))
  { [ "$ref" = MATCH ] && [ "$rc" = 0 ]; } || { [ "$ref" != MATCH ] && [ "$rc" = 1 ]; } || par_bad=$((par_bad+1))
done
[ "$par_bad" = 0 ] && ok "d3 compare parity: wrapper verdict == reference verdict on $par_n outputs" || ko "d3 compare parity ($par_bad of $par_n differ)"
grep -q "^ENV_LC LC_ALL= LC_MESSAGES=C" "$T/log" && [ "$(grep -c '^ENV_LC LC_ALL= LC_MESSAGES=C' "$T/log")" = 1 ] && ok "d3 call (only) runs with LC_ALL='' LC_MESSAGES=C" || ko "d3 LC env"
# Data N2: a caller LC_ALL/LC_MESSAGES (inherited by every other psql call) is still cleared for d3.
# C.UTF-8 rather than de_DE.UTF-8: that locale is not installed on the box (and may not be on an agent), and the
# fake psql (bash) would then print a setlocale warning into its own output. Any non-C value proves it.
rc="$(run "${DBP[@]}" LC_ALL=C.UTF-8 LC_MESSAGES=C.UTF-8 LANG=C.UTF-8)"
[ "$rc" = 0 ] && [ "$(grep -c '^ENV_LC LC_ALL= LC_MESSAGES=C$' "$T/log")" = 1 ] \
  && [ "$(grep -c '^ENV_LC LC_ALL=C.UTF-8 LC_MESSAGES=C.UTF-8$' "$T/log")" = "$(( $(grep -c '^ENV_LC ' "$T/log") - 1 ))" ] \
  && [ "$(grep -c '^ENV_LC ' "$T/log")" -gt 1 ] \
  && ok "(N2) caller LC_ALL=C.UTF-8: d3 still runs with LC_ALL='' LC_MESSAGES=C; the other calls keep the caller's value" || ko "(N2) caller LC_ALL (exit $rc)"

# --- session guard (D2(c) and P2-1) ---
# #1312 session_guard before each Day C check call (GUARD_BAD_FROM: the n-th guard call and later report is_superuser=on).
G_NOGO='Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO.'
MUST="$G_NOGO" MUSTNOT='^psql .*-f ' check "dayB-post: superuser on the first guard stops before any check" 1 "${DBP[@]}" GUARD_BAD_FROM=1
MUST="$G_NOGO" MUSTNOT='-f [^ ]*/grant-assertions\.sql' check "dayB-post (P2-1): superuser at the guard before GA is NO-GO, GA does not run" 1 "${DBP[@]}" GUARD_BAD_FROM=2
MUST="$G_NOGO" MUSTNOT='-f [^ ]*/check-app-role' check "dayB-post (P2-1): superuser at the guard before check-app-role is NO-GO" 1 "${DBP[@]}" GUARD_BAD_FROM=3
MUST="$G_NOGO" MUSTNOT='-f [^ ]*/release-postchecks\.sql' check "dayB-post (P2-1): superuser at the guard before postchecks is NO-GO" 1 "${DBP[@]}" GUARD_BAD_FROM=4
MUST="$G_NOGO" MUSTNOT='-f [^ ]*/d3-owner-checks\.sql' check "dayB-post (P2-1): superuser at the guard before d3 is NO-GO" 1 "${DBP[@]}" GUARD_BAD_FROM=5
MUST="$G_NOGO" check "dayB-post: kit test mode (arggon.check_ci=1) on the guard is NO-GO" 1 "${DBP[@]}" "GUARD_OUT=$(gl true false true '"$user", public')"

# --- dayB-post content NO-GOs (T-B-*) ---
OPT_HDR_T='NOTICE:  strict DEFINER EXECUTE: option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291); expires at step 3 completion or Day C + 14 days, whichever is first (c_dayc_expiry 2026-11-26)'
for st in GA CAR POST; do
  case $st in GA) base="$GA_B" ;; CAR) base="$CAR_H" ;; POST) base="$P07_ACC" ;; esac
  MUST='NO-GO for Day C' check "dayB-post (T-B-WARN): the dayA-allowed WARNING in $st is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$base"$'\n'"psql:/x.sql:1: $WARN_LINE"
  MUST='NO-GO for Day C' check "dayB-post (T-B-WARN): WARNING: mid-line in $st is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$base"$'\nINFO  x WARNING: y'
  MUST='NO-GO for Day C' check "dayB-post (T-B-OID): the migrator oid in $st is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$base"$'\nNOTICE:  INFO oid fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc'
done
for st in CAR POST; do
  case $st in CAR) base="$CAR_H" ;; POST) base="$P07_ACC" ;; esac
  for stop in 'option B exception EXPIRED' 'requires M57 in __EFMigrationsHistory (absent)' 'option B exception inert'; do
    MUST='NO-GO for Day C' check "dayB-post (T-B-STOPSTR): '$stop' in $st with psql rc 0 is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$base"$'\nNOTICE:  strict DEFINER EXECUTE: '"$stop"
  done
  MUST='option B accepted header exactly once|dayc_scan stopped on the (check-app-role|postchecks \(P07\)) stream' check "dayB-post (T-B-HEADER-MISSING-$st) is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$(grep -vF "$OPT_HDR_T" <<<"$base")"
  l1="$(grep -m1 'option B L1 accepted' <<<"$CAR_H")"
  MUST='NO-GO for Day C' check "dayB-post (T-B-LDUP): a duplicated L-line in $st is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$base"$'\n'"$l1"
  MUST='NO-GO for Day C' check "dayB-post (T-B-L31): a 31st L-line in $st is NO-GO" 1 "${DBP[@]}" "${st}_OUT=$base"$'\n'"${l1/purge_/zz_purge_}"
done
l1="$(grep -m1 'option B L1 accepted' <<<"$CAR_H")"
MUST='NO-GO for Day C' check "dayB-post (T-B-LNEAR): a near-miss L-line (one space) in CAR is NO-GO" 1 "${DBP[@]}" "CAR_OUT=${CAR_H/"$l1"/"${l1/ via / via  }"}"
MUST='NO-GO for Day C' check "dayB-post (T-B-XSTREAM): P00 on the CAR stream is NO-GO" 1 "${DBP[@]}" "CAR_OUT=$CAR_H"$'\nNOTICE:  INFO P00 phase=dayB user=github-actions-arggonstores now_utc=2026-11-12 10:50:00Z'
MUST='NO-GO for Day C' check "dayB-post (T-B-XSTREAM): an L-line on the P07 stream is NO-GO" 1 "${DBP[@]}" "POST_OUT=$P07_ACC"$'\n'"$l1"
MUST='check-app-role psql exited non-zero|dayc_scan stopped' check "dayB-post: check-app-role rc 3 is NO-GO" 1 "${DBP[@]}" CAR_EXIT=3
MUST='grant-assertions dayB psql exited non-zero' MUSTNOT='-f .*/check-app-role' check "dayB-post: GA rc 3 stops before check-app-role" 1 "${DBP[@]}" GA_EXIT=3
MUST='P01 is not the M57 head' check "dayB-post: P01 rows=98 is NO-GO" 1 "${DBP[@]}" "POST_OUT=${P07_ACC/rows=99 (expected/rows=98 (expected}"
MUST='P00 is not phase=dayB as the migrator' check "dayB-post: P00 for another user is NO-GO" 1 "${DBP[@]}" "POST_OUT=${P07_ACC/P00 phase=dayB user=github-actions-arggonstores/P00 phase=dayB user=postgres}"

# --- dayC-w3t-verify (T-C-*) ---
MUST='w3t-verify passed as' check "dayC-w3t-verify (T-C-HEALTHY): w3t-verify only (no VB1c pre-M27), rc 0" 0 "${DCV[@]}"
no_leak "dayC-w3t-verify pass"
s_="$(seq_of)"
[ "$s_" = "GUARD GUARD w3t-verify-1036.sql " ] && ok "dayC-w3t-verify: order guard + w3t-verify only; no validate/d3/prechecks/postchecks/GA" || ko "dayC order ($s_)"
wl="$(grep -E '^psql .*-f [^ ]*/w3t-verify-1036\.sql' "$T/log")"
[ "$(grep -oE -- '-v [^ ]+' <<<"$wl" | tr '\n' ' ')" = "-v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores " ] \
  && [ "$(seq_of)" = "GUARD GUARD w3t-verify-1036.sql " ] \
  && ok "dayC-w3t-verify (T-ARGV-NEW): w3t gets only -v migrator; a session guard precedes it" || ko "T-ARGV-NEW ($wl)"
[ "$(grep -c '^ENV_PGPASSWORD=.* ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ENV_PGHOSTADDR' "$T/log")" = 3 ] \
  && ! grep -v '^ENV_' "$T/log" | grep -q "$MARK" && ok "dayC-w3t-verify (T-PGOPTS/S3): w3t and the 2 guards at 120s/2s read-only; token only in PGPASSWORD" || ko "dayC PGOPTIONS/S3"
# REGRESSION (the defect this leaf fixes): the exact ADO 1571 state -- W3T applied, M27 pending,
# VB1c FAIL -- must be GO because dayC-w3t-verify no longer runs validate-prechecks at this slot.
MUST='w3t-verify passed as' MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayC-w3t-verify (T-C-1571): W3T-applied/M27-pending FAIL VB1c (ADO 1571) is tolerated; validate not run" 0 "${DCV[@]}" "VAL_OUT=$VAL_1571" VAL_EXIT=1
# And dayB-post, after M28, is where the VB1c PASS is required: the Day B INFO form is NO-GO there.
MUST='VB1c line is not the one this phase expects' check "dayB-post (T-B-VB1c-SWAP): the Day B INFO VB1c form is NO-GO after M28 (expects PASS)" 1 "${DBP[@]}" "VAL_OUT=$VAL_B"
MUST='validate-prechecks psql exited non-zero' check "dayB-post (T-B-1571-FAIL): the exact ADO 1571 FAIL VB1c output (VAL_EXIT=1) is NO-GO after M28" 1 "${DBP[@]}" "VAL_OUT=$VAL_1571" VAL_EXIT=1
# VB2 is slot-dependent too: the pre-W4 "not created yet" form (M55 receptor columns absent) must be
# NO-GO at the dayB-post/M57 slot, and the post-M57 PASS form must be NO-GO at dayB-validate's W3 head.
VAL_C_PREW4_VB2="$(sed 's|PASS VB2 Stores satisfy all #1266 CHECKs|PASS VB2 receptor columns not created yet: 0 violations by construction (all start NULL / 0)|' <<<"$VAL_C")"
MUST='VB2 line is not the one this phase expects' check "dayB-post (T-B-VB2-SLOT): the pre-W4 VB2 'not created yet' form is NO-GO at M57" 1 "${DBP[@]}" "VAL_OUT=$VAL_C_PREW4_VB2"
# Pre-W3 VB1c (the W3 head has no StoreId column) but post-M57 VB2: only the VB2 slot must be refused.
VAL_C_POSTVB2_PREVB1C="$(sed 's|PASS VB1c StoreId column present and equals parent order StoreId on every row|INFO VB1c PaymentTransactions.StoreId not created yet (fill-trigger migration / M27 pending)|' <<<"$VAL_C")"
WARGS=(--validate-stage dayB-postW3)
MUST='VB2 line is not the one this phase expects' check "dayB-validate (T-VS-VB2-SLOT): the post-M57 VB2 PASS form is NO-GO at the W3 head" 1 "${DBV[@]}" "HEAD_OUT=$W3H" "VAL_OUT=$VAL_C_POSTVB2_PREVB1C"
WARGS=()
for neg in trg col fn m57 when w05; do
  NEG_OUT="$(cat "$FX/w3t_neg_$neg.txt")"
  MUST='w3t-verify psql exited non-zero' MUSTNOT='-f .*/validate-prechecks\.sql' check "dayC-w3t-verify (T-C-NEG-$neg): psql rc 3 is NO-GO, validate does not run" 1 "${DCV[@]}" W3T_EXIT=3 "W3T_OUT=$NEG_OUT"
  MUST='w3t-verify printed WARNING, FAIL or ERROR' check "dayC-w3t-verify (T-C-NEG-$neg): FAIL text with rc 0 is still NO-GO" 1 "${DCV[@]}" "W3T_OUT=$NEG_OUT"
done
for r in 67 69; do
  MUST='W01 is not the W3T head' check "dayC-w3t-verify (T-C-ROWS): rows=$r is NO-GO" 1 "${DCV[@]}" "W3T_OUT=${W3T_H/rows=68/rows=$r}"
done
MUST='w3t-verify printed WARNING' check "dayC-w3t-verify (T-WARN-NEW): the dayA-allowed WARNING in w3t-verify is NO-GO" 1 "${DCV[@]}" "W3T_OUT=$W3T_H"$'\n'"$WARN_LINE"
MUST='validate-prechecks printed WARNING' check "dayB-post (T-WARN-NEW): a WARNING in validate is NO-GO" 1 "${DBP[@]}" "VAL_OUT=$VAL_C"$'\nWARNING:  x'
MUST='unexpected NOTICE lines' check "dayC-w3t-verify (rev1): a 14th NOTICE line is NO-GO" 1 "${DCV[@]}" "W3T_OUT=$W3T_H"$'\nNOTICE:  INFO W99 extra'
MUST='W03b is not one of the two pinned body forms' check "dayC-w3t-verify (rev1): W03b with another md5 is NO-GO" 1 "${DCV[@]}" "W3T_OUT=${W3T_H/0ddf983da9e77b987039e03ca5111c80 (CRLF/1e0000000000000000000000000000ff (CRLF}"
MUST='w3t-verify passed as' check "dayC-w3t-verify (rev1): W03b LF form passes" 0 "${DCV[@]}" "W3T_OUT=${W3T_H/0ddf983da9e77b987039e03ca5111c80 (CRLF/fc04e2883ad2b37b6723cfa91a2ee77d (LF}"
MUST='W03b is not one of the two pinned body forms' check "dayC-w3t-verify (rev1): W03b md5/form mismatch (CRLF md5 labelled LF) is NO-GO" 1 "${DCV[@]}" "W3T_OUT=${W3T_H/(CRLF form)/(LF form)}"
MUST='required line missing or repeated' check "dayC-w3t-verify (rev1): W03 body md5 changed is NO-GO" 1 "${DCV[@]}" "W3T_OUT=${W3T_H/body md5 fc04e2883ad2b37b6723cfa91a2ee77d/body md5 fc04e2883ad2b37b6723cfa91a2ee77e}"
MUST='W00 is not the migrator' check "dayC-w3t-verify: W00 for another user is NO-GO" 1 "${DCV[@]}" "W3T_OUT=${W3T_H/W00 user=github-actions-arggonstores/W00 user=postgres}"
MUST='required line missing or repeated' check "dayC-w3t-verify: W3T VERIFY PASSED twice is NO-GO" 1 "${DCV[@]}" "W3T_OUT=$W3T_H"$'\nNOTICE:  W3T VERIFY PASSED'
MUST='did not log the pinned search_path' check "dayC-w3t-verify: w3t without the pinned search_path is NO-GO" 1 "${DCV[@]}" "W3T_OUT=${W3T_H/ pg_catalog, public, pg_temp/ public}"
MUST="$G_NOGO" MUSTNOT='-f [^ ]*/w3t-verify-1036\.sql' check "dayC-w3t-verify (P2-1): superuser at the guard before w3t-verify is NO-GO" 1 "${DCV[@]}" GUARD_BAD_FROM=2
MUST="$G_NOGO" MUSTNOT='-f [^ ]*/validate-prechecks\.sql' check "dayB-post (P2-1): superuser at the guard before validate (guard 5) is NO-GO" 1 "${DBP[@]}" GUARD_BAD_FROM=5
MUST="$G_NOGO" check "dayC-w3t-verify (P2-1): kit test mode on the guard is NO-GO" 1 "${DCV[@]}" "GUARD_OUT=$(gl true false true '"$user", public')"
# T-V-VA / T-V-VB3
MUST='unevaluated constraint' check "dayB-post validate (T-V-VA): INFO VA  ... not evaluated is NO-GO" 1 "${DBP[@]}" "VAL_OUT=${VAL_C/NOTICE:  INFO VA no NOT VALID constraints present/NOTICE:  INFO VA  x on y (type t) not evaluated}"
MUST='printed WARNING, FAIL' check "dayB-post validate (T-V-VA): FAIL VA is NO-GO" 1 "${DBP[@]}" "VAL_OUT=${VAL_C/NOTICE:  INFO VA no NOT VALID constraints present/NOTICE:  FAIL VA x on y: 2 violations}"
MUST='Part A output is not all-zero' check "dayB-post validate (T-V-VA): PASS VA with nonzero violations is NO-GO" 1 "${DBP[@]}" "VAL_OUT=${VAL_C/NOTICE:  INFO VA no NOT VALID constraints present/NOTICE:  PASS VA x on y: 3 violations}"
MUST='validate-prechecks \(dayC\) passed' check "dayB-post validate: PASS VA lines with 0 violations pass" 0 "${DBP[@]}" "VAL_OUT=${VAL_C/NOTICE:  INFO VA no NOT VALID constraints present/NOTICE:  PASS VA ck_a on t1: 0 violations$'\n'NOTICE:  PASS VA fk_b on t2: 0 violations}"
MUST='VB3 line has an unexpected shape' check "dayB-post validate (T-V-VB3): VB3 for another table is NO-GO" 1 "${DBP[@]}" "VAL_OUT=${VAL_C/VB3 OperationalPurgeAuthorizations/VB3 OtherTable}"
MUST='VB3 line has an unexpected shape' check "dayB-post validate (T-V-VB3): VB3 different text is NO-GO" 1 "${DBP[@]}" "VAL_OUT=${VAL_C/(expected 0 before its VALIDATE on prod; Part A judges violations)/(ok)}"
MUST='validate-prechecks psql exited non-zero' check "dayB-post validate: psql rc 3 is NO-GO" 1 "${DBP[@]}" VAL_EXIT=3

# --- pins (T-PIN-*, S5) on scratch repo copies: one changed byte with a regenerated .sha256 ---
mk_pinrepo() { R2="$T/repo-pin"; rm -rf "$R2"; mkdir -p "$R2/scripts"; cp -R "$ROOT/scripts/deploy" "$ROOT/scripts/db" "$R2/scripts/"; }
pin_edit() { # $1 repo-relative file, $2 phase, $3 expected stop text
  mk_pinrepo
  printf '\n-- edited\n' >> "$R2/$1"
  [ ! -f "$R2/${1%.*}.sha256" ] || (cd "$R2" && sha256sum "$1" > "${1%.*}.sha256")
  RUNROOT="$R2" run RELEASE_PRECHECKS_PHASE="$2" >/dev/null || true
  rc="$(RUNROOT="$R2" run RELEASE_PRECHECKS_PHASE="$2")"
  [ "$rc" = 2 ] && grep -qF -- "$3" "$T/out" && ! grep -q 'get-access-token' "$T/out" && ! grep -q '^psql ' "$T/out" \
    && ok "(T-PIN) edited $1 with a matching pin exits 2 before any token ($2)" || ko "T-PIN $1 (exit $rc)"
}
pin_edit scripts/db/dayc/w3t-verify-1036.sql dayC-w3t-verify 'w3t-verify-1036.sql is not the gated file; stopped.'
pin_edit scripts/db/dayc/validate-prechecks.sql dayB-post 'validate-prechecks.sql is not the 2135 kit file; stopped.'
pin_edit scripts/db/d3-owner-checks.sql dayB-post 'd3-owner-checks.sql is not the pinned file; stopped.'
pin_edit scripts/db/dayc/d3-owner-checks.dayB-post.exact dayB-post 'a d3 baseline file is not the pinned file; stopped.'
pin_edit scripts/db/dayc/d3-owner-checks.dayB-post.shapes dayB-post 'a d3 baseline file is not the pinned file; stopped.'
WARGS=(--validate-stage dayB-preW3)
pin_edit scripts/db/dayc/rd8-catalog-preview.sql dayB-validate 'R-D8 catalog preview (rd8-catalog-preview.sql) is not the pinned gated file; stopped.'
WARGS=()
pin_edit 'scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql' dayB-post 'is not the gated fa3c6c86 file; stopped.'
mk_pinrepo; rm "$R2/scripts/db/dayc/d3-owner-checks.dayB-post.shapes"
MUST='a d3 baseline file is missing, empty or a symlink' MUSTNOT='get-access-token' RUNROOT="$R2" check "(T-PIN-BASE) a missing d3 baseline exits 2 before any token" 2 "${DBP[@]}"
ln -s ../../../../x "$R2/scripts/db/dayc/d3-owner-checks.dayB-post.shapes"
MUST='a d3 baseline file is missing, empty or a symlink' MUSTNOT='get-access-token' RUNROOT="$R2" check "(T-PIN-BASE) a symlinked d3 baseline exits 2 before any token" 2 "${DBP[@]}"
# Data N1: .shapes must be 8 unique non-blank lines and .exact 26 non-blank lines, asserted before the
# token even when the file AND the wrapper's PINNED_*_SHA constant are re-pinned together (scratch copy).
base_repin() { # $1 baseline file (repo-relative), $2 PINNED_* constant name, $3 awk program for the edit
  mk_pinrepo
  awk "$3" "$ROOT/$1" > "$R2/$1"
  local s; s="$(sha256sum "$R2/$1" | cut -d' ' -f1)"
  sed -i "s/^$2='[0-9a-f]*'\$/$2='$s'/" "$R2/scripts/deploy/run-release-prechecks.sh"
  grep -qx "$2='$s'" "$R2/scripts/deploy/run-release-prechecks.sh" || ko "base_repin could not re-pin $2"
}
BL_NOGO='a d3 baseline file does not have the pinned line count'
base_repin scripts/db/dayc/d3-owner-checks.dayB-post.shapes PINNED_D3_SHAPES_SHA '{print} NR==1{print}'
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) a duplicated .shapes pattern line (re-pinned, 9 lines) exits 2 before any token" 2 "${DBP[@]}"
WARGS=(--validate-stage dayB-preW3)
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) dayB-validate: the same duplicated .shapes pattern exits 2 before any token" 2 "${DBV[@]}"
WARGS=()
base_repin scripts/db/dayc/d3-owner-checks.dayB-post.shapes PINNED_D3_SHAPES_SHA 'NR==1{f=$0} NR<8{print} NR==8{print f}'
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) a duplicated .shapes pattern replacing a line (re-pinned, still 8 lines) exits 2 before any token" 2 "${DBP[@]}"
base_repin scripts/db/dayc/d3-owner-checks.dayB-post.shapes PINNED_D3_SHAPES_SHA 'NR<8{print}'
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) a .shapes with 7 lines (re-pinned) exits 2 before any token" 2 "${DBP[@]}"
base_repin scripts/db/dayc/d3-owner-checks.dayB-post.shapes PINNED_D3_SHAPES_SHA 'NR==4{print ""} {print}'
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) a .shapes with a blank line (re-pinned) exits 2 before any token" 2 "${DBP[@]}"
base_repin scripts/db/dayc/d3-owner-checks.dayB-post.exact PINNED_D3_EXACT_SHA '{print} NR==1{print}'
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) a .exact with a duplicated line (re-pinned, 27 lines) exits 2 before any token" 2 "${DBP[@]}"
base_repin scripts/db/dayc/d3-owner-checks.dayB-post.exact PINNED_D3_EXACT_SHA 'NR>1{print}'
MUST="$BL_NOGO" MUSTNOT='get-access-token' RUNROOT="$R2" check "(N1) a .exact with 25 lines (re-pinned) exits 2 before any token" 2 "${DBP[@]}"
grep -qx 'D3_SHAPES_LINES=8' "$ROOT/scripts/deploy/run-release-prechecks.sh" && grep -qx 'D3_EXACT_LINES=26' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && [ "$(grep -c '' "$ROOT/scripts/db/dayc/d3-owner-checks.dayB-post.shapes")" = 8 ] && [ "$(grep -c '' "$ROOT/scripts/db/dayc/d3-owner-checks.dayB-post.exact")" = 26 ] \
  && ok "(N1) D3_SHAPES_LINES=8 / D3_EXACT_LINES=26 are constants and match the committed baselines (8 + 26 = 34)" || ko "(N1) baseline line-count constants"

# --- TF_BUILD overrides and exact paths for the new seams (T-CI-OVR-NEW) ---
for v in W3T_SQL_FILE=scripts/db/dayc/validate-prechecks.sql "W3T_PIN_FILE=$T/x.sha256"; do
  MUST="${v%%=*} is pinned for CI and was overridden" MUSTNOT='get-access-token' check_ci "TF_BUILD (T-CI-OVR-NEW): ${v%%=*} override is refused" 2 RELEASE_PRECHECKS_PHASE=dayC-w3t-verify "$v"
done
for v in VALIDATE_SQL_FILE=scripts/db/dayc/w3t-verify-1036.sql "VALIDATE_PIN_FILE=$T/x.sha256" \
         'CAR_SQL_FILE=scripts/db/dayc/x.sql' "CAR_PIN_FILE=$T/x.sha256"; do
  MUST="${v%%=*} is pinned for CI and was overridden" MUSTNOT='get-access-token' check_ci "TF_BUILD (T-CI-OVR-NEW): ${v%%=*} override is refused" 2 RELEASE_PRECHECKS_PHASE=dayB-post "$v"
done
MUST='W3T_SQL_FILE must be scripts/db/dayc/w3t-verify-1036.sql' MUSTNOT='get-access-token' check "W3T_SQL_FILE other path exits 2" 2 "${DCV[@]}" W3T_SQL_FILE=./scripts/db/dayc/w3t-verify-1036.sql
MUST='VALIDATE_SQL_FILE must be scripts/db/dayc/validate-prechecks.sql' MUSTNOT='get-access-token' check "VALIDATE_SQL_FILE other path exits 2" 2 "${DCV[@]}" VALIDATE_SQL_FILE=scripts/db/dayc/../dayc/validate-prechecks.sql
MUST='W3T_PIN_FILE is invalid' MUSTNOT='get-access-token' check "W3T_PIN_FILE with .. exits 2" 2 "${DCV[@]}" W3T_PIN_FILE=scripts/db/../db/dayc/w3t-verify-1036.sha256
MUST='VALIDATE_PIN_FILE is invalid' MUSTNOT='get-access-token' check "VALIDATE_PIN_FILE with .. exits 2" 2 "${DCV[@]}" VALIDATE_PIN_FILE=scripts/../scripts/db/dayc/validate-prechecks.sha256
# R-D8/G-8 preview seam: TF_BUILD refusals, exact paths, and a healthy pinned-defaults run.
WARGS=(--validate-stage dayB-preW3)
for v in 'RD8_SQL_FILE=scripts/db/dayc/validate-prechecks.sql' "RD8_PIN_FILE=$T/x.sha256"; do
  MUST="${v%%=*} is pinned for CI and was overridden" MUSTNOT='get-access-token' check_ci "TF_BUILD (T-CI-OVR-NEW): ${v%%=*} override is refused" 2 RELEASE_PRECHECKS_PHASE=dayB-validate "$v"
done
MUST='RD8_SQL_FILE must be scripts/db/dayc/rd8-catalog-preview.sql' MUSTNOT='get-access-token' check "RD8_SQL_FILE other path exits 2" 2 "${DBV[@]}" RD8_SQL_FILE=./scripts/db/dayc/rd8-catalog-preview.sql
MUST='RD8_PIN_FILE is invalid' MUSTNOT='get-access-token' check "RD8_PIN_FILE with .. exits 2" 2 "${DBV[@]}" RD8_PIN_FILE=scripts/db/../db/dayc/rd8-catalog-preview.sha256
rc="$(run_ci "${DBV[@]}")"
[ "$rc" = 0 ] && grep -q 'dayB-validate (dayB-preW3) passed' "$T/out" && ok "TF_BUILD: dayB-validate passes with the pinned R-D8 defaults" || ko "TF_BUILD dayB-validate (exit $rc)"
WARGS=()
rc="$(run_ci "${DCV[@]}")"
[ "$rc" = 0 ] && grep -q 'w3t-verify passed as' "$T/out" && ok "TF_BUILD: dayC-w3t-verify passes with the pinned defaults (w3t only)" || ko "TF_BUILD dayC (exit $rc)"
rc="$(run_ci "${DBP[@]}")"
[ "$rc" = 0 ] && grep -q 'd3-owner-checks matched the committed baseline' "$T/out" && ok "TF_BUILD: dayB-post passes with the pinned defaults" || ko "TF_BUILD dayB-post (exit $rc)"
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='get-access-token' check "T-PHASE: 'dayC-w3t-verify ' (trailing space) exits 2" 2 "RELEASE_PRECHECKS_PHASE=dayC-w3t-verify "
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='get-access-token' check "T-PHASE: 'dayc-w3t-verify' (case) exits 2" 2 RELEASE_PRECHECKS_PHASE=dayc-w3t-verify

# T-NOGO-TEXT (S4): every nogo_c message is a literal with no '$'.
nc="$(grep -oE 'nogo_c "[^"]*"' "$ROOT/scripts/deploy/run-release-prechecks.sh")"
[ "$(grep -c . <<<"$nc")" -ge 40 ] && ! grep -q '\$' <<<"$nc" && ! grep -vE '^[[:space:]]*#' "$ROOT/scripts/deploy/run-release-prechecks.sh" | grep -qE 'nogo_c [^"(]' \
  && ok "S4 (T-NOGO-TEXT): every nogo_c message is a fixed literal" || ko "S4: a nogo_c message is not a fixed literal ($(grep -c . <<<"$nc"))"
# Security P2-1 / P3-1 / P3-2: session guard before the first database check, every phase.
for ph in dayA dayB dayA-post; do
  out_for="$PASS_OUT"; [ "$ph" = dayA ] && out_for="$DAYA_OUT"
  rc="$(run RELEASE_PRECHECKS_PHASE=$ph "PSQL_OUT=$out_for")"
  first="$(grep '^psql ' "$T/log" | head -1)"
  if [ "$rc" = 0 ] && [[ "$first" == *"-At -c SELECT 'session_guard|super_off='||(current_setting('is_superuser')='off')::text||'|check_ci_empty='||(coalesce(current_setting('arggon.check_ci',true),'')='')::text||'|read_only='||(current_setting('transaction_read_only')='on')::text||'|search_path_hex='||encode(convert_to(current_setting('search_path'),'UTF8'),'hex')"* ]] \
     && [ "$(grep -c "session_guard|" "$T/log")" = 1 ] \
     && grep -qF 'Session guard OK: is_superuser=off, arggon.check_ci unset/empty, read-only=on; session search_path="$user", public' "$T/out"; then
    ok "$ph: the fixed session guard query is the first psql call, exactly once, and logs search_path"
  else ko "$ph session guard first (exit $rc)"; fi
done
grep -A1 "^psql .*-c SELECT 'session_guard|super_off='" "$T/log" | grep -qF 'ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ' \
  && grep -A1 "^psql .*-c SHOW search_path" "$T/log" | grep -qF 'ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ' \
  && [ "$(grep -cF 'statement_timeout=120s' "$T/log")" = 2 ] \
  && ok "P3-2: guard and SHOW search_path run with statement_timeout=120s and lock_timeout=2s (kit runs unchanged)" || ko "P3-2 short timeouts"
for ph in dayA dayB dayA-post; do
  MUST='Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO.' MUSTNOT='-f .*\.sql' \
    check "$ph: guard NO-GO on a superuser session (is_superuser=on)" 1 RELEASE_PRECHECKS_PHASE=$ph "GUARD_OUT=$(gl false true true '"$user", public')"
done
MUST='Session guard: superuser, kit test mode' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO on kit test mode (arggon.check_ci=1)" 1 "${DAP[@]}" "GUARD_OUT=$(gl true false true '"$user", public')"
MUST='Session guard: superuser, kit test mode' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO on arggon.check_ci=0 (only unset/empty is accepted)" 1 "${DAP[@]}" "GUARD_OUT=$(gl true false true '"$user", public')"
MUST='Session guard: superuser, kit test mode' MUSTNOT='-f .*\.sql' check "dayB: guard NO-GO on a non-read-only session" 1 "GUARD_OUT=$(gl true true false '"$user", public')"
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO on a missing row" 1 "${DAP[@]}" 'GUARD_OUT='
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayA: guard NO-GO on a duplicate row" 1 RELEASE_PRECHECKS_PHASE=dayA "PSQL_OUT=$DAYA_OUT" "GUARD_OUT=$GL_OK"$'\n'"$GL_OK"
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayB: guard NO-GO on an extra non-guard line" 1 "GUARD_OUT=$GL_OK"$'\nnoise'
MUST='Session guard psql failed' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO when the guard psql fails" 1 "${DAP[@]}" GUARD_EXIT=2
INJ_G='##vso[task.setvariable variable=GO]true'
rc="$(run "${DAP[@]}" "GUARD_OUT=$(gl false true true "$INJ_G")")"
[ "$rc" = 1 ] && ! grep -qF "$INJ_G" "$T/stdout" && grep -qF '##vso[task.logissue type=error]Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO.' "$T/stdout" \
  && ok "guard NO-GO text is fixed (no psql output interpolated)" || ko "guard fixed text (exit $rc)"
rc="$(run "${DAP[@]}" "GUARD_OUT=$(gl true true true "$INJ_G")")"
[ "$rc" = 0 ] && ! grep -qF "$INJ_G" "$T/stdout" && grep -qF 'session search_path=#~#vso' "$T/stdout" \
  && ok "guard search_path log is neutralized" || ko "guard search_path log neutralize (exit $rc)"
# G-1 (Reviewer #1312 5858038125): per-field booleans computed in SQL, whole-line exact match, no prefix.
G1N='Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO.'
for ph in dayA-post dayB-post dayC-w3t-verify; do
  case $ph in dayA-post) A=("${DAP[@]}");; dayB-post) A=("${DBP[@]}");; *) A=("${DCV[@]}");; esac
  MUST="$G1N" MUSTNOT='-f .*\.sql' check "$ph (G-1): old-format spoof (check_ci='|on|x', read-only off) is refused" 1 "${A[@]}" 'GUARD_OUT=session_guard|off||on|x|off|"$user", public'
  MUST="$G1N" MUSTNOT='-f .*\.sql' check "$ph (G-1): check_ci starting with '|on|' (check_ci_empty=false) is refused" 1 "${A[@]}" "GUARD_OUT=$(gl true false true '"$user", public')"
  MUST="$G1N" MUSTNOT='-f .*\.sql' check "$ph (G-1): OK fields with raw text appended (no prefix match)" 1 "${A[@]}" "GUARD_OUT=${GL_OK}|on"
done
MUST="$G1N" MUSTNOT='-f .*\.sql' check "dayA-post (G-1): raw '|on|' spliced before the booleans is refused" 1 "${DAP[@]}" 'GUARD_OUT=session_guard|on||super_off=true|check_ci_empty=true|read_only=true|search_path_hex='
MUST="$G1N" MUSTNOT='-f .*\.sql' check "dayA-post (G-1): uppercase/odd hex is refused" 1 "${DAP[@]}" 'GUARD_OUT=session_guard|super_off=true|check_ci_empty=true|read_only=true|search_path_hex=2A3'
MUST="$G1N" MUSTNOT='-f .*\.sql' check "dayA-post (G-1): 't' instead of 'true' is refused" 1 "${DAP[@]}" 'GUARD_OUT=session_guard|super_off=t|check_ci_empty=t|read_only=t|search_path_hex='
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayA-post (G-1): check_ci with embedded newlines (spoofed guard rows) is refused" 1 "${DAP[@]}" $'GUARD_OUT=session_guard|super_off=true|check_ci_empty=false|read_only=true|search_path_hex=\n'"$GL_OK"$'\n|on|'
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayB-post (G-1): a second, valid-looking guard row after an embedded newline is refused" 1 "${DBP[@]}" "GUARD_OUT=$(gl true false true x)"$'\n'"$GL_OK"
rc="$(run "${DAP[@]}" "GUARD_OUT=$(gl true true true $'a\nb|on|##vso[x]')")"
[ "$rc" = 0 ] && grep -qF 'session search_path=a?b|on|#~#vso[x]' "$T/out" && ! grep -qF '##vso[x]' "$T/stdout" \
  && ok "G-1: search_path is hex-carried; decoded only for the log (newline -> ?, <hash><hash>vso neutralized)" || ko "G-1 search_path decode (exit $rc)"

# search_path enforcement: while EXPECTED_SESSION_SEARCH_PATH is empty (TODO, Data) the guard logs only;
# once set, a different search_path is NO-GO. Proven on a scratch copy with the constant set.
grep -qx "EXPECTED_SESSION_SEARCH_PATH=''" "$ROOT/scripts/deploy/run-release-prechecks.sh" && grep -q 'TODO(search_path, Data)' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && ok "EXPECTED_SESSION_SEARCH_PATH is a single TODO constant, empty until Data confirms prod's value" || ko "EXPECTED_SESSION_SEARCH_PATH constant"
R="$T/repo-sp"; rm -rf "$R"; mkdir -p "$R/scripts/deploy" "$R/scripts/db"
sed "s/^EXPECTED_SESSION_SEARCH_PATH=''\$/EXPECTED_SESSION_SEARCH_PATH='\"\$user\", public'/" "$ROOT/scripts/deploy/run-release-prechecks.sh" > "$R/scripts/deploy/run-release-prechecks.sh"; chmod +x "$R/scripts/deploy/run-release-prechecks.sh"
cp "$ROOT"/scripts/db/*.sql "$ROOT"/scripts/db/*.sha256 "$R/scripts/db/"
sp_run() { : > "$T/log"; rm -f "$T/log.n" "$T/log.g"; (cd "$R" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayA-post POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" PSQL_OUT2="$D3_PASS" "$@" scripts/deploy/run-release-prechecks.sh ${WARGS[@]+"${WARGS[@]}"}) >"$T/stdout" 2>&1; echo $?; }
rc="$(sp_run)"; [ "$rc" = 0 ] && ok "guard with EXPECTED_SESSION_SEARCH_PATH set: the expected search_path passes" || ko "guard expected search_path (exit $rc)"
rc="$(sp_run "GUARD_OUT=$(gl true true true 'public, "$user"')")"
[ "$rc" = 1 ] && grep -qF 'Session guard: search_path is not the expected value; stopped before any check. NO-GO.' "$T/stdout" && ! grep -q -- '-f ' "$T/log" \
  && ok "guard with EXPECTED_SESSION_SEARCH_PATH set: a wrong search_path is NO-GO before any check" || ko "guard wrong search_path (exit $rc)"
rc="$(run "${DAP[@]}" "GUARD_OUT=$(gl true true true 'public, "$user"')")"
[ "$rc" = 0 ] && grep -qF 'session search_path=public, "$user"' "$T/out" && ok "guard (TODO mode): a different search_path is logged, not enforced" || ko "guard TODO mode (exit $rc)"

# Security P3-4: the :183 EXPIRED WARNING is NO-GO alone and next to the allowed line.
EXP_LINE="${PP}WARNING:  strict DEFINER EXECUTE: option B exception EXPIRED (today 2026-11-27 > c_dayc_expiry 2026-11-26); inert, azure_pg_admin lines FAIL"
MUST='did not appear exactly once' MUSTNOT='-f .*/grant-assertions\.sql' check "dayA-post (P3-4): EXPIRED WARNING alone is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "$EXP_LINE")"
MUST='unexpected WARNING in release-postchecks dayA' MUSTNOT='-f .*/grant-assertions\.sql' check "dayA-post (P3-4): EXPIRED WARNING next to the allowed line is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE}"$'\n'"$EXP_LINE")"
grep -q "RAISE WARNING 'strict DEFINER EXECUTE: option B exception EXPIRED (today % > c_dayc_expiry %); inert, azure_pg_admin lines FAIL'" "$ROOT/scripts/db/release-postchecks.sql" \
  && ok "P3-4 fixture matches the kit's EXPIRED RAISE WARNING (release-postchecks.sql:183)" || ko "P3-4 EXPIRED fixture vs kit"


echo "run-release-prechecks harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
