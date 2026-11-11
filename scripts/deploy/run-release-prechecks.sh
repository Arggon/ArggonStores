#!/usr/bin/env bash
# Read-only Day A / Day B precheck (release plan G7): run the pinned
# scripts/db/release-prechecks.sql as the migrator, then scripts/db/d3-owner-checks.sql
# (non-strict: no -v strict; both phases). Never applies migrations, never deploys,
# never starts db-scripts.
# Phase dayA-post (after W2, before W3): instead of release-prechecks, run the pinned
# 2135 kit copies scripts/db/release-postchecks.sql (-v phase=dayA) and
# scripts/db/grant-assertions.sql (-v phase=dayA) as hard stops, then the same
# non-strict d3-owner-checks.sql.
#
# Auth: same as check-table-owners.sh (AzureCLI@2 session, Entra token as
# password, admin name looked up by the token's oid). The token only lives in
# PGPASSWORD for the psql child; never argv/logs. The job fails closed unless
# the principal is github-actions-arggonstores (object id
# fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc).
#
# Inputs: AZURE_RESOURCE_GROUP (required; CI pin: ArggonStoresProd),
# RELEASE_PRECHECKS_PHASE (dayA|dayB|dayA-post), PG_SERVER (default/CI pin
# postgres-zte5gyclyjcfe), PG_DATABASE (default/CI pin stores).
# Test seams (local only; refused when TF_BUILD is set): AZ, PSQL, PIN_FILE,
# D3_PIN_FILE, POST_PIN_FILE, GA_PIN_FILE, EXPECTED_MIGRATOR, EXPECTED_MIGRATOR_OID,
# EXPECTED_API_LOGIN, and the connection/libpq settings above. SQL_FILE, D3_SQL_FILE,
# POST_SQL_FILE and GA_SQL_FILE must already be the repo kit paths. Under TF_BUILD the wrapper also refuses a non-empty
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
PINNED_PG_SERVER='postgres-zte5gyclyjcfe'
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
# The one WARNING a healthy release-postchecks dayA prints (kit sql/release-postchecks.sql:192;
# M57 is absent at Day A, so option B is inert). Whole line after the psql prefix strip, two
# spaces after "WARNING:". Allowed exactly once, and only for postchecks in dayA-post.
POST_DAYA_WARN_ALLOW='WARNING:  strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL'
# Session guard (Security P2-1/P3-1): one fixed query, run through run_psql before the first
# database check in every phase. It must return exactly one row:
#   session_guard|<is_superuser>|<arggon.check_ci, '' if unset>|<transaction_read_only>|<search_path>
# and the first four fields must be exactly session_guard|off||on| (not superuser, kit test mode
# off, read-only session). PR-2's phases call session_guard too.
SESSION_GUARD_SQL="SELECT 'session_guard|'||current_setting('is_superuser')||'|'||coalesce(current_setting('arggon.check_ci',true),'')||'|'||current_setting('transaction_read_only')||'|'||current_setting('search_path')"
SESSION_GUARD_PREFIX='session_guard|off||on|'
# TODO(search_path, Data): prod's session search_path is NOT confirmed yet. While this is empty the
# guard only LOGS search_path (fixed format); set it to the confirmed value (e.g. '"$user", public')
# to make the guard require it exactly. Change it only with Data's confirmation and Security's ack.
EXPECTED_SESSION_SEARCH_PATH=''
PINNED_EXPECTED_MIGRATOR='github-actions-arggonstores'
PINNED_EXPECTED_MIGRATOR_OID='fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc'
PINNED_EXPECTED_API_LOGIN='api_identity-zte5gyclyjcfe'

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
EXPECTED_MIGRATOR="${EXPECTED_MIGRATOR:-$PINNED_EXPECTED_MIGRATOR}"
EXPECTED_MIGRATOR_OID="${EXPECTED_MIGRATOR_OID:-$PINNED_EXPECTED_MIGRATOR_OID}"
EXPECTED_API_LOGIN="${EXPECTED_API_LOGIN:-$PINNED_EXPECTED_API_LOGIN}"
phase="${RELEASE_PRECHECKS_PHASE:-}"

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
  dayA|dayB|dayA-post) ;;
  *) echo "##vso[task.logissue type=error]RELEASE_PRECHECKS_PHASE is invalid: use dayA, dayB or dayA-post." >&2; exit 2 ;;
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
if [ "$phase" = dayA-post ]; then
  # Both pins (the .sha256 file and the hard-coded 2135 value) are checked on the
  # verified copies before any token is fetched.
  prepare_kit "$POST_SQL_FILE" "$POST_PIN_FILE" "release-postchecks.sql" POST_COPY
  prepare_kit "$GA_SQL_FILE" "$GA_PIN_FILE" "grant-assertions.sql" GA_COPY
  [ "$(sha256sum -- "$POST_COPY" | awk '{print $1}')" = "$PINNED_POST_SHA" ] \
    || { echo "##vso[task.logissue type=error]release-postchecks.sql is not the 2135 kit file; stopped." >&2; exit 2; }
  [ "$(sha256sum -- "$GA_COPY" | awk '{print $1}')" = "$PINNED_GA_SHA" ] \
    || { echo "##vso[task.logissue type=error]grant-assertions.sql is not the 2135 kit file; stopped." >&2; exit 2; }
else
  prepare_kit "$SQL_FILE" "$PIN_FILE" "release-prechecks.sql" SQL_COPY
fi
prepare_kit "$D3_SQL_FILE" "$D3_PIN_FILE" "d3-owner-checks.sql" D3_COPY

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
  # Optional first argument --short-timeouts (session guard, SHOW search_path; Security P3-2):
  # adds statement_timeout=120s and lock_timeout=2s. The kit files set their own SET LOCAL values.
  local pgopt='-c default_transaction_read_only=on'
  if [ "${1:-}" = --short-timeouts ]; then
    pgopt="$pgopt -c statement_timeout=120s -c lock_timeout=2s"
    shift
  fi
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
}

# Drop the "psql:<file>:<line>: " prefix psql puts on server messages under -f. Required-line
# and WARNING checks run on this stripped copy, never on the neutralized print.
# Session guard (Security P2-1): fixed query, fixed NO-GO text, exactly one guard row.
session_guard() {
  local g_out g_rc g_line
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
  if [[ "$g_line" != "$SESSION_GUARD_PREFIX"* ]]; then
    echo "##vso[task.logissue type=error]Session guard: superuser, kit test mode or a non-read-only session; stopped before any check. NO-GO." >&2; exit 1
  fi
  if [ -n "$EXPECTED_SESSION_SEARCH_PATH" ] && [ "$g_line" != "$SESSION_GUARD_PREFIX$EXPECTED_SESSION_SEARCH_PATH" ]; then
    echo "##vso[task.logissue type=error]Session guard: search_path is not the expected value; stopped before any check. NO-GO." >&2; exit 1
  fi
  printf 'Session guard OK: is_superuser=off, arggon.check_ci unset/empty, read-only=on; session search_path=%s\n' "${g_line#"$SESSION_GUARD_PREFIX"}" | neutralize
}
session_guard

strip_prefix() { sed -E 's/^psql:[^[:space:]]+:[0-9]+: //'; }
# Security S4: $1 is always a fixed literal; never psql output or a variable.
nogo() { echo "##vso[task.logissue type=error]$1; NO-GO before W3." >&2; exit 1; }
cnt_fx() { grep -cFx -- "$1" <<<"$2" || true; }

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
  # Security S2: the dayA-post WARNING allowance never applies here; any WARNING is NO-GO.
  if printf '%s\n' "$out" | strip_prefix | grep -qF -- 'WARNING:'; then
    echo "##vso[task.logissue type=error]Release precheck printed a WARNING; precheck stopped." >&2; exit 1
  fi
  echo "Release precheck $phase passed as $user" | neutralize
fi

# d3-owner-checks: non-strict (no -v strict; the kit defaults strict to 0), every phase,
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
