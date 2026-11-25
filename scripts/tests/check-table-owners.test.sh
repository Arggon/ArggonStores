#!/usr/bin/env bash



set -uo pipefail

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
OID="11111111-2222-3333-4444-555555555555"
MARK="TOKxSECRETxMARK"
payload="$(printf '{"oid":"%s"}' "$OID" | base64 | tr -d '=\n' | tr '/+' '_-')"
TOKEN="eyJhbGciOiJSUzI1NiJ9.${payload}.${MARK}"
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
echo "psql $*" >> "$LOG"
echo "ENV_PGPASSWORD=$PGPASSWORD ENV_PGSSLMODE=$PGSSLMODE ENV_PGSSLROOTCERT=$PGSSLROOTCERT ENV_SSL_CERT_FILE=${SSL_CERT_FILE-<unset>} ENV_SSL_CERT_DIR=${SSL_CERT_DIR-<unset>}" >> "$LOG"
echo BEGIN
[ -z "${PSQL_OUT:-}" ] || printf '%s\n' "$PSQL_OUT"
echo COMMIT
exit "${PSQL_EXIT:-0}"
SH
chmod +x "$T/bin/"*
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; sed "s/$MARK/<TOKEN>/g; s/^/     /" "$T/out"; }
run() { : > "$T/log"; (cd "$ROOT" && env -i PATH="/usr/bin:/bin" LOG="$T/log" AZ="$T/bin/az" PSQL="$T/bin/psql" AZURE_RESOURCE_GROUP=rg "$@" scripts/deploy/check-table-owners.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
check() { local name="$1" want="$2"; shift 2; local rc; rc="$(run "$@")"; local good=1
  [ "$rc" = "$want" ] || good=0
  [ -z "${MUST:-}" ] || grep -qE -- "$MUST" "$T/out" || good=0
  [ -z "${MUSTNOT:-}" ] || ! grep -qE -- "$MUSTNOT" "$T/out" || good=0
  [ $good = 1 ] && ok "$name" || ko "$name (exit $rc, want $want)"; MUST=""; MUSTNOT=""; }
no_leak() {
  if grep -v '^ENV_' "$T/log" | grep -q "$MARK"; then ko "$1: token in argv"; return; fi
  if grep -v 'task.setsecret' "$T/stdout" | grep -q "$MARK"; then ko "$1: token in output"; return; fi
  ok "$1: token not in argv or output"; }

MUST='Table-owner check passed' check "all tables owned by the migrator passes" 0
no_leak "pass"
grep -q "ENV_PGPASSWORD=$TOKEN ENV_PGSSLMODE=verify-full ENV_PGSSLROOTCERT=system" "$T/log" && ok "token passed only via PGPASSWORD, sslmode=verify-full with system CA" || ko "PGPASSWORD/sslmode"
grep -q -- "-U github-actions-arggonstores -d stores" "$T/log" && ok "signs in as the Entra admin name from the token oid" || ko "user"
grep -q "BEGIN TRANSACTION READ ONLY" "$T/log" && ok "query runs in a READ ONLY transaction" || ko "read only"
grep -qE "INSERT|UPDATE |DELETE|ALTER|GRANT|REASSIGN|DROP" "$T/log" && ko "no write statements" || ok "no write statements"
MUST='2 table\(s\) in public are not owned' check "owner mismatch fails with exit 4" 4 "PSQL_OUT=api_identity-zte5gyclyjcfe|Products
api_identity-zte5gyclyjcfe|Sales"
grep -qE 'api_identity-zte5gyclyjcfe +Products' "$T/out" && ok "mismatch lists owner and table" || ko "mismatch listing"
no_leak "mismatch"
MUST='query failed \(psql exit 2\)' check "psql failure exits 1" 1 PSQL_EXIT=2
MUST='Could not get an Entra token' MUSTNOT='^psql' check "token failure exits 3, no psql" 3 AZ_TOKEN_EXIT=1
MUST='not a Microsoft Entra admin' MUSTNOT='^psql' check "not an Entra admin exits 3" 3 ADMIN_NAME=None
MUST='PG_SERVER is invalid' MUSTNOT='get-access-token' check "invalid PG_SERVER exits 2 before any token" 2 'PG_SERVER=x;y'
MUST='PG_DATABASE is invalid' MUSTNOT='get-access-token' check "invalid PG_DATABASE exits 2" 2 'PG_DATABASE=a b'
MUST='psql not found' check "missing psql exits 1" 1 PSQL=/nonexistent/psql
MUST='^  #~#vso\[task.setvariable' MUSTNOT='^  ##vso' check "owner names can't inject ##vso" 4 'PSQL_OUT=##vso[task.setvariable variable=X]1|t'
MUST='Tables not owned by' check "under ADO the token is masked" 4 TF_BUILD=True 'PSQL_OUT=o|t'
grep -q "task.setsecret\]$TOKEN" "$T/stdout" && ok "setsecret for the token" || ko "setsecret"
grep -q 'PGSSLMODE=verify-full' "$ROOT/scripts/deploy/check-table-owners.sh"   && grep -q 'PGSSLROOTCERT=system' "$ROOT/scripts/deploy/check-table-owners.sh"   && ok "check-table-owners.sh pins verify-full with the system CA" || ko "script sslmode pin"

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
  ko "owners env-shim run (exit $rc)"
elif ! grep -qF "ENV_PGPASSWORD=$TOKEN ENV_PGSSLMODE=verify-full ENV_PGSSLROOTCERT=system" "$T/log"; then
  ko "owners: token did not reach psql environment with exact value"
elif ! grep -q '^ENV argv:' "$T/log"; then
  ko "owners: env shim did not log argv"
elif grep '^ENV argv:' "$T/log" | grep -qF "$MARK"; then
  ko "owners: token appears in env argv"
elif grep -v -e '^ENV_' -e '^ENV argv:' "$T/log" | grep -qF "$MARK"; then
  ko "owners: token appears in argv"
elif ! grep -q 'ENV_SSL_CERT_FILE=<unset> ENV_SSL_CERT_DIR=<unset>' "$T/log" || grep -qF '/tmp/p36-evil' "$T/log"; then
  ko "owners: SSL_CERT_FILE/SSL_CERT_DIR reached psql"
else
  ok "owners: exact token in psql env, SSL cert redirects dropped, token never in any argv"
fi
echo "check-table-owners harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
