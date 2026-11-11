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
  *"-c SELECT 'session_guard|'"*) echo "psql $*" >> "$LOG"
    echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGSSLROOTCERT=$PGSSLROOTCERT ENV_PGOPTIONS=$PGOPTIONS ENV_PGHOSTADDR=${PGHOSTADDR-<unset>} ENV_SSL_CERT_FILE=${SSL_CERT_FILE-<unset>} ENV_SSL_CERT_DIR=${SSL_CERT_DIR-<unset>}" >> "$LOG"
    [ -z "${GUARD_OUT+x}" ] && printf '%s\n' 'session_guard|off||on|"$user", public' || { [ -z "$GUARD_OUT" ] || printf '%s\n' "$GUARD_OUT"; }
    exit "${GUARD_EXIT:-0}" ;;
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
# dayA-post: route by the -f file (release-postchecks / grant-assertions); else the call order.
f=""; prev=""
for a in "$@"; do [ "$prev" = "-f" ] && f="$a"; prev="$a"; done
case "$f" in
  */release-postchecks.sql) [ -z "${POST_OUT:-}" ] || printf '%s\n' "$POST_OUT"; exit "${POST_EXIT:-0}" ;;
  */grant-assertions.sql) [ -z "${GA_OUT:-}" ] || printf '%s\n' "$GA_OUT"; exit "${GA_EXIT:-0}" ;;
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
run() { : > "$T/log"; rm -f "$T/log.n"; (cd "$ROOT" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayB PSQL_OUT="$PASS_OUT" PSQL_OUT2="$D3_PASS" POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" "$@" scripts/deploy/run-release-prechecks.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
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
  : > "$T/log"; rm -f "$T/log.n"
  (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log"     AZURE_RESOURCE_GROUP=ArggonStoresProd RELEASE_PRECHECKS_PHASE=dayB     PSQL_OUT="$PASS_OUT" PSQL_OUT2="$D3_PASS" POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" TF_BUILD=True "$@"     scripts/deploy/run-release-prechecks.sh) >"$T/stdout" 2>&1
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
  : > "$T/log"; rm -f "$T/log.n"
  (cd "$R" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayA-post \
     POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" PSQL_OUT2="$D3_PASS" scripts/deploy/run-release-prechecks.sh) >"$T/stdout" 2>&1 && rc=0 || rc=$?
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
: > "$T/log"; rm -f "$T/log.n"
(cd "$R" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayA-post scripts/deploy/run-release-prechecks.sh) >"$T/stdout" 2>&1 && rc=0 || rc=$?
[ "$rc" = 2 ] && grep -q 'grant-assertions.sql must not be a symlink' "$T/stdout" && ! grep -q 'get-access-token' "$T/log" \
  && ok "dayA-post (T-SYMLINK): a symlinked grant-assertions.sql exits 2 before any token" || ko "T-SYMLINK (exit $rc)"
# T-PHASE.
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='get-access-token' check "T-PHASE: 'dayA-post ' (trailing space) exits 2" 2 "RELEASE_PRECHECKS_PHASE=dayA-post "
MUST='RELEASE_PRECHECKS_PHASE is invalid' MUSTNOT='##vso\[task.setvariable' check "T-PHASE: dayA-post + injected <hash><hash>vso is not echoed" 2 $'RELEASE_PRECHECKS_PHASE=dayA-post\n##vso[task.setvariable variable=X]1'
# T-A-ARGS / T-A-ORDER: no admin_set_role; SHOW search_path is logged right before d3.
rc="$(run "${DAP[@]}")"
seq_="$(grep '^psql ' "$T/log" | sed -E 's/.*-f [^ ]*\/([a-z0-9-]+\.sql).*/\1/; s/.*-c SHOW search_path.*/SHOW/; s/.*-c SELECT .session_guard.*/GUARD/' | tr '\n' ' ')"
[ "$rc" = 0 ] && [ "$seq_" = "GUARD release-postchecks.sql grant-assertions.sql SHOW d3-owner-checks.sql " ] && ! grep -q 'admin_set_role' "$T/log" \
  && grep -q 'SHOW search_path (before d3-owner-checks):' "$T/out" \
  && ok "dayA-post (T-A-ORDER/ARGS): postchecks, GA, SHOW search_path, d3; no admin_set_role" || ko "T-A-ORDER ($seq_, exit $rc)"
MUST='SHOW search_path before d3-owner-checks failed' MUSTNOT='-f .*/d3-owner-checks\.sql' check "a failing SHOW search_path before d3 stops the run" 1 SHOW_EXIT=2

# Security P2-1 / P3-1 / P3-2: session guard before the first database check, every phase.
for ph in dayA dayB dayA-post; do
  out_for="$PASS_OUT"; [ "$ph" = dayA ] && out_for="$DAYA_OUT"
  rc="$(run RELEASE_PRECHECKS_PHASE=$ph "PSQL_OUT=$out_for")"
  first="$(grep '^psql ' "$T/log" | head -1)"
  if [ "$rc" = 0 ] && [[ "$first" == *"-At -c SELECT 'session_guard|'||current_setting('is_superuser')||'|'||coalesce(current_setting('arggon.check_ci',true),'')||'|'||current_setting('transaction_read_only')||'|'||current_setting('search_path')"* ]] \
     && [ "$(grep -c "session_guard|" "$T/log")" = 1 ] \
     && grep -qF 'Session guard OK: is_superuser=off, arggon.check_ci unset/empty, read-only=on; session search_path="$user", public' "$T/out"; then
    ok "$ph: the fixed session guard query is the first psql call, exactly once, and logs search_path"
  else ko "$ph session guard first (exit $rc)"; fi
done
grep -A1 "^psql .*-c SELECT 'session_guard|'" "$T/log" | grep -qF 'ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ' \
  && grep -A1 "^psql .*-c SHOW search_path" "$T/log" | grep -qF 'ENV_PGOPTIONS=-c default_transaction_read_only=on -c statement_timeout=120s -c lock_timeout=2s ' \
  && [ "$(grep -cF 'statement_timeout=120s' "$T/log")" = 2 ] \
  && ok "P3-2: guard and SHOW search_path run with statement_timeout=120s and lock_timeout=2s (kit runs unchanged)" || ko "P3-2 short timeouts"
for ph in dayA dayB dayA-post; do
  MUST='Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO.' MUSTNOT='-f .*\.sql' \
    check "$ph: guard NO-GO on a superuser session (is_superuser=on)" 1 RELEASE_PRECHECKS_PHASE=$ph 'GUARD_OUT=session_guard|on||on|"$user", public'
done
MUST='Session guard: superuser, kit test mode' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO on kit test mode (arggon.check_ci=1)" 1 "${DAP[@]}" 'GUARD_OUT=session_guard|off|1|on|"$user", public'
MUST='Session guard: superuser, kit test mode' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO on arggon.check_ci=0 (only unset/empty is accepted)" 1 "${DAP[@]}" 'GUARD_OUT=session_guard|off|0|on|"$user", public'
MUST='Session guard: superuser, kit test mode' MUSTNOT='-f .*\.sql' check "dayB: guard NO-GO on a non-read-only session" 1 'GUARD_OUT=session_guard|off||off|"$user", public'
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO on a missing row" 1 "${DAP[@]}" 'GUARD_OUT='
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayA: guard NO-GO on a duplicate row" 1 RELEASE_PRECHECKS_PHASE=dayA "PSQL_OUT=$DAYA_OUT" $'GUARD_OUT=session_guard|off||on|"$user", public\nsession_guard|off||on|"$user", public'
MUST='did not return exactly one guard row' MUSTNOT='-f .*\.sql' check "dayB: guard NO-GO on an extra non-guard line" 1 $'GUARD_OUT=session_guard|off||on|"$user", public\nnoise'
MUST='Session guard psql failed' MUSTNOT='-f .*\.sql' check "dayA-post: guard NO-GO when the guard psql fails" 1 "${DAP[@]}" GUARD_EXIT=2
INJ_G='##vso[task.setvariable variable=GO]true'
rc="$(run "${DAP[@]}" "GUARD_OUT=session_guard|on||on|$INJ_G")"
[ "$rc" = 1 ] && ! grep -qF "$INJ_G" "$T/stdout" && grep -qF '##vso[task.logissue type=error]Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO.' "$T/stdout" \
  && ok "guard NO-GO text is fixed (no psql output interpolated)" || ko "guard fixed text (exit $rc)"
rc="$(run "${DAP[@]}" "GUARD_OUT=session_guard|off||on|$INJ_G")"
[ "$rc" = 0 ] && ! grep -qF "$INJ_G" "$T/stdout" && grep -qF 'session search_path=#~#vso' "$T/stdout" \
  && ok "guard search_path log is neutralized" || ko "guard search_path log neutralize (exit $rc)"
# search_path enforcement: while EXPECTED_SESSION_SEARCH_PATH is empty (TODO, Data) the guard logs only;
# once set, a different search_path is NO-GO. Proven on a scratch copy with the constant set.
grep -qx "EXPECTED_SESSION_SEARCH_PATH=''" "$ROOT/scripts/deploy/run-release-prechecks.sh" && grep -q 'TODO(search_path, Data)' "$ROOT/scripts/deploy/run-release-prechecks.sh" \
  && ok "EXPECTED_SESSION_SEARCH_PATH is a single TODO constant, empty until Data confirms prod's value" || ko "EXPECTED_SESSION_SEARCH_PATH constant"
R="$T/repo-sp"; rm -rf "$R"; mkdir -p "$R/scripts/deploy" "$R/scripts/db"
sed "s/^EXPECTED_SESSION_SEARCH_PATH=''\$/EXPECTED_SESSION_SEARCH_PATH='\"\$user\", public'/" "$ROOT/scripts/deploy/run-release-prechecks.sh" > "$R/scripts/deploy/run-release-prechecks.sh"; chmod +x "$R/scripts/deploy/run-release-prechecks.sh"
cp "$ROOT"/scripts/db/*.sql "$ROOT"/scripts/db/*.sha256 "$R/scripts/db/"
sp_run() { : > "$T/log"; rm -f "$T/log.n"; (cd "$R" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayA-post POST_OUT="$POST_PASS" GA_OUT="$GA_PASS" PSQL_OUT2="$D3_PASS" "$@" scripts/deploy/run-release-prechecks.sh) >"$T/stdout" 2>&1; echo $?; }
rc="$(sp_run)"; [ "$rc" = 0 ] && ok "guard with EXPECTED_SESSION_SEARCH_PATH set: the expected search_path passes" || ko "guard expected search_path (exit $rc)"
rc="$(sp_run 'GUARD_OUT=session_guard|off||on|public, "$user"')"
[ "$rc" = 1 ] && grep -qF 'Session guard: search_path is not the expected value; stopped before any check. NO-GO.' "$T/stdout" && ! grep -q -- '-f ' "$T/log" \
  && ok "guard with EXPECTED_SESSION_SEARCH_PATH set: a wrong search_path is NO-GO before any check" || ko "guard wrong search_path (exit $rc)"
rc="$(run "${DAP[@]}" 'GUARD_OUT=session_guard|off||on|public, "$user"')"
[ "$rc" = 0 ] && grep -qF 'session search_path=public, "$user"' "$T/out" && ok "guard (TODO mode): a different search_path is logged, not enforced" || ko "guard TODO mode (exit $rc)"

# Security P3-4: the :183 EXPIRED WARNING is NO-GO alone and next to the allowed line.
EXP_LINE="${PP}WARNING:  strict DEFINER EXECUTE: option B exception EXPIRED (today 2026-11-27 > c_dayc_expiry 2026-11-26); inert, azure_pg_admin lines FAIL"
MUST='did not appear exactly once' MUSTNOT='-f .*/grant-assertions\.sql' check "dayA-post (P3-4): EXPIRED WARNING alone is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "$EXP_LINE")"
MUST='unexpected WARNING in release-postchecks dayA' MUSTNOT='-f .*/grant-assertions\.sql' check "dayA-post (P3-4): EXPIRED WARNING next to the allowed line is NO-GO" 1 "${DAP[@]}" "POST_OUT=$(post_fixture "${PP}${WARN_LINE}"$'\n'"$EXP_LINE")"
grep -q "RAISE WARNING 'strict DEFINER EXECUTE: option B exception EXPIRED (today % > c_dayc_expiry %); inert, azure_pg_admin lines FAIL'" "$ROOT/scripts/db/release-postchecks.sql" \
  && ok "P3-4 fixture matches the kit's EXPIRED RAISE WARNING (release-postchecks.sql:183)" || ko "P3-4 EXPIRED fixture vs kit"

echo "run-release-prechecks harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
