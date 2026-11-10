#!/usr/bin/env bash
# Hermetic tests for scripts/deploy/run-release-prechecks.sh (read-only G7 kit precheck).
# Fake az and psql through the AZ/PSQL seams; no network, no database. Needs bash, base64, jq.
#   scripts/tests/run-release-prechecks.test.sh [repo-root]
set -uo pipefail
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
n=0
[ -f "$LOG.n" ] && n="$(cat "$LOG.n")"
n=$((n+1))
printf '%s\n' "$n" > "$LOG.n"
echo "psql $*" >> "$LOG"
echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGOPTIONS=$PGOPTIONS" >> "$LOG"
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
run() { : > "$T/log"; rm -f "$T/log.n"; (cd "$ROOT" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg RELEASE_PRECHECKS_PHASE=dayB PSQL_OUT="$PASS_OUT" PSQL_OUT2="$D3_PASS" "$@" scripts/deploy/run-release-prechecks.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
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
grep -q "ENV_PGPASSWORD=$TOKEN ENV_PGSSLMODE=require" "$T/log" && ok "token passed only via PGPASSWORD, sslmode=require" || ko "PGPASSWORD/sslmode"
grep -q -- "-U github-actions-arggonstores -d stores" "$T/log" && ok "signs in as github-actions-arggonstores" || ko "user"
grep -q -- "-v phase=dayB" "$T/log" && grep -q -- "-v migrator=github-actions-arggonstores" "$T/log" && grep -q -- "-f scripts/db/release-prechecks.sql" "$T/log" && ok "psql is invoked with phase, migrator and the pinned file" || ko "psql argv"
grep -q "Kit pin OK: scripts/db/release-prechecks.sql" "$T/out" && grep -q "Kit pin OK: scripts/db/d3-owner-checks.sql" "$T/out" && ok "pin check passes before psql" || ko "pin OK log"
# d3 after a passing kit, both default dayB flags, non-strict.
grep -q -- "-v migrator=github-actions-arggonstores" "$T/log" && grep -q -- "-v api_login=api_identity-zte5gyclyjcfe" "$T/log" && grep -q -- "-f scripts/db/d3-owner-checks.sql" "$T/log" && ok "d3 runs after release-prechecks with migrator and api_login" || ko "d3 argv"
if grep -- '-f scripts/db/d3-owner-checks.sql' "$T/log" | grep -q -- '-v strict'; then ko "d3 must be non-strict (no -v strict)"; else ok "d3 is non-strict (no -v strict)"; fi
n_pgopt="$(grep -c 'ENV_PGOPTIONS=-c default_transaction_read_only=on' "$T/log" || true)"
[ "$n_pgopt" = 2 ] && ok "PGOPTIONS=-c default_transaction_read_only=on on both psql runs" || ko "PGOPTIONS ($n_pgopt, want 2)"
grep -q 'd3-owner-checks passed (non-strict)' "$T/out" && ok "d3 success is logged on dayB" || ko "d3 success log"

# Sha mismatch refuses before any token.
echo "0000000000000000000000000000000000000000000000000000000000000000  scripts/db/release-prechecks.sql" > "$T/bad.sha256"
MUST='does not match its sha256 pin' MUSTNOT='get-access-token' check "sha mismatch refuses before any token" 2 "PIN_FILE=$T/bad.sha256"
MUSTNOT="$MARK" check "sha mismatch prints no token" 2 "PIN_FILE=$T/bad.sha256"
# empty / missing pin
MUST='missing, unreadable or empty' MUSTNOT='get-access-token' check "empty pin refuses before any token" 2 "PIN_FILE=$T/missing.sha256"
echo "0000000000000000000000000000000000000000000000000000000000000000  scripts/db/d3-owner-checks.sql" > "$T/bad-d3.sha256"
MUST='d3-owner-checks.sql does not match its sha256 pin' MUSTNOT='get-access-token' check "d3 sha mismatch refuses before any token" 2 "D3_PIN_FILE=$T/bad-d3.sha256"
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
MUST='did not print PASS C14 no duplicate' MUSTNOT='-f scripts/db/d3-owner-checks.sql' check "dayB missing PASS C14 fails closed" 1 "PSQL_OUT=$ABSENT"
NO_B=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  PASS C14 no duplicate (Provider,ProviderPaymentId)\nNOTICE:  INFO C14c UX_PaymentTransactions_Provider_ProviderPaymentId present=false\nNOTICE:  RELEASE PRECHECK dayB PASSED'
MUST='did not print INFO C14b' MUSTNOT='-f scripts/db/d3-owner-checks.sql' check "dayB missing INFO C14b fails closed" 1 "PSQL_OUT=$NO_B"
NO_C=$'NOTICE:  PASS C02 running as migrator\nNOTICE:  PASS C14 no duplicate (Provider,ProviderPaymentId)\nNOTICE:  INFO C14b PaymentTransactions with NULL ProviderPaymentId=0\nNOTICE:  RELEASE PRECHECK dayB PASSED'
MUST='did not print INFO C14c' MUSTNOT='-f scripts/db/d3-owner-checks.sql' check "dayB missing INFO C14c fails closed" 1 "PSQL_OUT=$NO_C"
MUST='d3-owner-checks psql exited 3' check "d3 non-zero exit fails the job" 1 PSQL_EXIT2=3 $'PSQL_OUT2=NOTICE:  D01 tables | FAIL | 1\nERROR:  D3 owner checks FAILED'
MUST='Release precheck dayA passed' check "pinned kit dayA pass runs d3 in both phases" 0 RELEASE_PRECHECKS_PHASE=dayA "PSQL_OUT=$DAYA_OUT"
grep -q -- "-v phase=dayA" "$T/log" && grep -q -- "-f scripts/db/d3-owner-checks.sql" "$T/log" && grep -q 'd3-owner-checks passed (non-strict)' "$T/out" && ok "dayA also runs d3 non-strict" || ko "dayA d3"
MUST='PG_SERVER is invalid' MUSTNOT='get-access-token' check "invalid PG_SERVER exits 2 before any token" 2 'PG_SERVER=x;y'
MUST='PG_DATABASE is invalid' MUSTNOT='get-access-token' check "invalid PG_DATABASE exits 2" 2 'PG_DATABASE=a b'
MUST='psql not found' check "missing psql exits 1" 1 PSQL=/nonexistent/psql
MUST='Release precheck dayB passed' check "under ADO the token is masked" 0 TF_BUILD=True
grep -q "task.setsecret]$TOKEN" "$T/stdout" && ok "setsecret for the token" || ko "setsecret"
no_leak "ado mask"

echo "run-release-prechecks harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
