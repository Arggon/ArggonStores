#!/usr/bin/env bash
# Read-only pre-deploy gate (prod deploy strategy runbook): every table in the public schema of
# the prod database must be owned by the migrator (the deploy service principal's Entra admin
# role, the one apply-migrations.sh signs in as) or by a role it is a member of. Otherwise
# migrations that ALTER those tables fail halfway ("must be owner") and #910's GRANTs and
# default privileges would be silently partial (docs/runbooks/migrate-before-deploy.md).
# Runs in the deploy stage before the migrations bundle; never writes (SELECT in a READ ONLY
# transaction). A mismatch prints owner + table names (no data) and exits 4.
#
# Auth: same as apply-migrations.sh (AzureCLI@2 session, Entra token as password, admin name looked
# up by the token's oid). The token only lives in PGPASSWORD for the psql child; never argv/logs.
# Inputs: AZURE_RESOURCE_GROUP (required), PG_SERVER (default postgres-cl-arggonstores),
# PG_DATABASE (default stores). Test seams (scripts/tests/check-table-owners.test.sh): AZ, PSQL.
# Exit codes: 0 all owned by the migrator, 1 query failed, 2 usage, 3 auth failed, 4 owner mismatch.
set -euo pipefail
set +x
AZ="${AZ:-az}"; PSQL="${PSQL:-psql}"
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-postgres-cl-arggonstores}"
PG_DATABASE="${PG_DATABASE:-stores}"
[[ "$PG_SERVER" =~ ^[a-z0-9-]+$ ]] || { echo "##vso[task.logissue type=error]PG_SERVER is invalid: use the Azure server name (lowercase letters, digits, '-')." >&2; exit 2; }
[[ "$PG_DATABASE" =~ ^[A-Za-z0-9_]+$ ]] || { echo "##vso[task.logissue type=error]PG_DATABASE is invalid: use letters, digits or '_'." >&2; exit 2; }
command -v "$PSQL" >/dev/null || { echo "##vso[task.logissue type=error]psql not found on this agent (install postgresql-client)." >&2; exit 1; }
neutralize() { sed -u 's/##\([vV][sS][oO]\)/#~#\1/g; s/##\[/#~#[/g'; }
mask() { if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$1"; fi; }

if ! token="$("$AZ" account get-access-token --resource-type oss-rdbms --query accessToken -o tsv 2>/dev/null)" || [ -z "$token" ]; then
  echo "##vso[task.logissue type=error]Could not get an Entra token for Postgres; owner check (and deploy) stopped." >&2; exit 3
fi
mask "$token"
oid="$(cut -d. -f2 <<<"$token" | tr '_-' '/+' | { b="$(cat)"; while [ $(( ${#b} % 4 )) -ne 0 ]; do b="$b="; done; printf '%s' "$b"; } | base64 -d 2>/dev/null | jq -r '.oid // empty' 2>/dev/null || true)"
[ -n "$oid" ] || { echo "##vso[task.logissue type=error]Entra token has no oid claim; owner check stopped." >&2; exit 3; }
user="$("$AZ" postgres flexible-server microsoft-entra-admin list -g "$AZURE_RESOURCE_GROUP" -s "$PG_SERVER" \
         --query "[?objectId=='$oid'].principalName | [0]" -o tsv 2>/dev/null || true)"
if [ -z "$user" ] || [ "$user" = "None" ]; then
  echo "##vso[task.logissue type=error]The deploy service principal (objectId $oid) is not a Microsoft Entra admin on $PG_SERVER; owner check stopped." >&2; exit 3
fi
echo "== Table-owner check on $PG_SERVER/$PG_DATABASE as $user (read-only)" | neutralize

# One row per table NOT owned by the migrator (or a role it belongs to): owner|table.
sql="BEGIN TRANSACTION READ ONLY;
SELECT tableowner || '|' || tablename FROM pg_catalog.pg_tables
 WHERE schemaname = 'public' AND tableowner <> current_user
   AND NOT pg_catalog.pg_has_role(current_user, tableowner, 'MEMBER')
 ORDER BY tableowner, tablename;
COMMIT;"
set +e
# Prefix assignments keep the token off argv. Drop SSL_CERT_FILE / SSL_CERT_DIR so
# OpenSSL cannot redirect the trust store under sslrootcert=system (same as run_psql).
out="$(PGPASSWORD="$token" PGSSLMODE=verify-full PGSSLROOTCERT=system PGCONNECT_TIMEOUT=20 PGOPTIONS="-c statement_timeout=30000" \
  env -u SSL_CERT_FILE -u SSL_CERT_DIR \
  "$PSQL" -X -q -A -t -v ON_ERROR_STOP=1 -h "$PG_SERVER.postgres.database.azure.com" -p 5432 -U "$user" -d "$PG_DATABASE" -c "$sql" 2>&1)"
rc=$?
set -e
# psql never prints the password; BEGIN/COMMIT tags and blank lines are dropped.
out="$(grep -v -e '^BEGIN$' -e '^COMMIT$' -e '^$' <<<"$out" || true)"
if [ "$rc" -ne 0 ]; then
  printf '%s\n' "$out" | neutralize >&2
  echo "##vso[task.logissue type=error]Table-owner query failed (psql exit $rc); deploy stopped." >&2; exit 1
fi
if [ -n "$out" ]; then
  n="$(grep -c . <<<"$out")"
  echo "Tables not owned by $user:" | neutralize
  printf '%s\n' "$out" | awk -F'|' '{printf "  %-40s %s\n", $1, $2}' | neutralize
  echo "##vso[task.logissue type=error]$n table(s) in public are not owned by the migrator. Reassign ownership first (separate approved change, ArggonManager/docs/runbooks/prod-deploy-strategy.md#table-owners); deploy stopped." >&2
  exit 4
fi
echo "Table-owner check passed: every public table is owned by $user (or a role it belongs to)" | neutralize
