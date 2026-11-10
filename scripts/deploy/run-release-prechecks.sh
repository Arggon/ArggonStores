#!/usr/bin/env bash
# Read-only Day A / Day B precheck (release plan G7): run the pinned
# scripts/db/release-prechecks.sql as the migrator, then scripts/db/d3-owner-checks.sql
# (non-strict: no -v strict; both phases). Never applies migrations, never deploys,
# never starts db-scripts.
#
# Auth: same as check-table-owners.sh (AzureCLI@2 session, Entra token as
# password, admin name looked up by the token's oid). The token only lives in
# PGPASSWORD for the psql child; never argv/logs. The job fails closed unless
# the principal is github-actions-arggonstores (object id
# fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc).
#
# Inputs: AZURE_RESOURCE_GROUP (required), RELEASE_PRECHECKS_PHASE (dayA|dayB),
# PG_SERVER (default postgres-zte5gyclyjcfe), PG_DATABASE (default stores).
# Test seams: AZ, PSQL, SQL_FILE, PIN_FILE, D3_SQL_FILE, D3_PIN_FILE,
# EXPECTED_MIGRATOR, EXPECTED_MIGRATOR_OID, EXPECTED_API_LOGIN.
# Exit codes: 0 PASSED, 1 precheck FAIL or psql failed, 2 usage/pin/phase,
# 3 auth failed.
set -euo pipefail
set +x
AZ="${AZ:-az}"; PSQL="${PSQL:-psql}"
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-postgres-zte5gyclyjcfe}"
PG_DATABASE="${PG_DATABASE:-stores}"
SQL_FILE="${SQL_FILE:-scripts/db/release-prechecks.sql}"
PIN_FILE="${PIN_FILE:-scripts/db/release-prechecks.sha256}"
D3_SQL_FILE="${D3_SQL_FILE:-scripts/db/d3-owner-checks.sql}"
D3_PIN_FILE="${D3_PIN_FILE:-scripts/db/d3-owner-checks.sha256}"
EXPECTED_MIGRATOR="${EXPECTED_MIGRATOR:-github-actions-arggonstores}"
EXPECTED_MIGRATOR_OID="${EXPECTED_MIGRATOR_OID:-fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc}"
EXPECTED_API_LOGIN="${EXPECTED_API_LOGIN:-api_identity-zte5gyclyjcfe}"
phase="${RELEASE_PRECHECKS_PHASE:-}"

[[ "$PG_SERVER" =~ ^[a-z0-9-]+$ ]] || { echo "##vso[task.logissue type=error]PG_SERVER is invalid: use the Azure server name (lowercase letters, digits, '-')." >&2; exit 2; }
[[ "$PG_DATABASE" =~ ^[A-Za-z0-9_]+$ ]] || { echo "##vso[task.logissue type=error]PG_DATABASE is invalid: use letters, digits or '_'." >&2; exit 2; }
[[ "$EXPECTED_API_LOGIN" =~ ^[A-Za-z0-9_-]+$ ]] || { echo "##vso[task.logissue type=error]EXPECTED_API_LOGIN is invalid: use letters, digits, '_' or '-'." >&2; exit 2; }
case "$phase" in
  dayA|dayB) ;;
  *) echo "##vso[task.logissue type=error]RELEASE_PRECHECKS_PHASE is invalid: use dayA or dayB." >&2; exit 2 ;;
esac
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

command -v "$PSQL" >/dev/null || { echo "##vso[task.logissue type=error]psql not found on this agent (install postgresql-client)." >&2; exit 1; }
neutralize() { sed -u 's/##\([vV][sS][oO]\)/#~#\1/g; s/##\[/#~#[/g'; }
mask() { if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$1"; fi; }

# Pin first (both kits): no token until the bytes match. Refuse a symlink, a
# missing or empty pin, a pin that is not exactly one GNU sha256sum line for
# this path, or a sha mismatch (sha256sum --strict -c).
verify_pin() {
  local sql="$1" pin="$2" label="$3"
  [ ! -L "$sql" ] || { echo "##vso[task.logissue type=error]$label must not be a symlink." >&2; exit 2; }
  [ ! -L "$pin" ] || { echo "##vso[task.logissue type=error]$label sha256 pin must not be a symlink." >&2; exit 2; }
  [ -f "$sql" ] && [ -r "$sql" ] || { echo "##vso[task.logissue type=error]$label is missing or unreadable." >&2; exit 2; }
  [ -f "$pin" ] && [ -r "$pin" ] && [ -s "$pin" ] || { echo "##vso[task.logissue type=error]$label sha256 pin is missing, unreadable or empty." >&2; exit 2; }
  local pin_lines pin_path
  pin_lines="$(wc -l < "$pin" | tr -d ' ')"
  pin_path="$(awk 'NF{print $2; exit}' "$pin")"
  if [ "$pin_lines" != 1 ] || [ "$pin_path" != "$sql" ]; then
    echo "##vso[task.logissue type=error]$label sha256 pin must be exactly one line naming $sql." >&2
    exit 2
  fi
  if ! sha256sum --strict -c "$pin" >/dev/null; then
    echo "##vso[task.logissue type=error]$label does not match its sha256 pin; precheck stopped." >&2
    exit 2
  fi
  echo "Kit pin OK: $sql matches $pin" | neutralize
}
verify_pin "$SQL_FILE" "$PIN_FILE" "release-prechecks.sql"
verify_pin "$D3_SQL_FILE" "$D3_PIN_FILE" "d3-owner-checks.sql"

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
echo "== Release prechecks phase=$phase on $PG_SERVER/$PG_DATABASE as $user (read-only)" | neutralize

run_psql() {
  PGPASSWORD="$token" PGSSLMODE=require PGCONNECT_TIMEOUT=20 \
    PGOPTIONS='-c default_transaction_read_only=on' \
    "$PSQL" -X -v ON_ERROR_STOP=1 "$@" \
      -h "$PG_SERVER.postgres.database.azure.com" -p 5432 -U "$user" -d "$PG_DATABASE" 2>&1
}

set +e
out="$(run_psql -v phase="$phase" -v migrator="$EXPECTED_MIGRATOR" -f "$SQL_FILE")"
rc=$?
set -e
# Surface NOTICE lines; drop only the empty ones. Never print the token (psql does
# not, and we neutralize ADO logging commands).
out="$(printf '%s\n' "$out" | grep -v -e '^$' || true)"
printf '%s\n' "$out" | neutralize
if [ "$rc" -ne 0 ]; then
  echo "##vso[task.logissue type=error]Release precheck psql exited $rc; precheck stopped." >&2; exit 1
fi
if printf '%s\n' "$out" | grep -qE 'NOTICE:[[:space:]]+FAIL |^FAIL |FAIL C[0-9]'; then
  echo "##vso[task.logissue type=error]Release precheck reported FAIL; precheck stopped." >&2; exit 1
fi
if ! printf '%s\n' "$out" | grep -qF "PASS C02 running as migrator"; then
  echo "##vso[task.logissue type=error]Release precheck did not print PASS C02 running as migrator; precheck stopped." >&2; exit 1
fi
if ! printf '%s\n' "$out" | grep -qF "RELEASE PRECHECK ${phase} PASSED"; then
  echo "##vso[task.logissue type=error]Release precheck did not print RELEASE PRECHECK ${phase} PASSED; precheck stopped." >&2; exit 1
fi
# L1: dayB GO requires the C14 lines (a missing column prints INFO C14 ... absent and must not pass).
if [ "$phase" = dayB ]; then
  if ! printf '%s\n' "$out" | grep -qF 'PASS C14 no duplicate (Provider,ProviderPaymentId)'; then
    echo "##vso[task.logissue type=error]Release precheck dayB did not print PASS C14 no duplicate (Provider,ProviderPaymentId); precheck stopped." >&2; exit 1
  fi
  if ! printf '%s\n' "$out" | grep -qF 'INFO C14b'; then
    echo "##vso[task.logissue type=error]Release precheck dayB did not print INFO C14b; precheck stopped." >&2; exit 1
  fi
  if ! printf '%s\n' "$out" | grep -qF 'INFO C14c'; then
    echo "##vso[task.logissue type=error]Release precheck dayB did not print INFO C14c; precheck stopped." >&2; exit 1
  fi
fi
echo "Release precheck $phase passed as $user" | neutralize

# d3-owner-checks: non-strict (no -v strict; the kit defaults strict to 0), both phases,
# after a passing release-prechecks. Fail the job on a non-zero exit. Print Dnn lines as-is.
echo "== d3-owner-checks (non-strict) on $PG_SERVER/$PG_DATABASE as $user" | neutralize
set +e
d3_out="$(run_psql -v migrator="$EXPECTED_MIGRATOR" -v api_login="$EXPECTED_API_LOGIN" -f "$D3_SQL_FILE")"
d3_rc=$?
set -e
d3_out="$(printf '%s\n' "$d3_out" | grep -v -e '^$' || true)"
printf '%s\n' "$d3_out" | neutralize
if [ "$d3_rc" -ne 0 ]; then
  echo "##vso[task.logissue type=error]d3-owner-checks psql exited $d3_rc; precheck stopped." >&2; exit 1
fi
echo "d3-owner-checks passed (non-strict) as $user" | neutralize
