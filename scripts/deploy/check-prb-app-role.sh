#!/usr/bin/env bash
set -euo pipefail
set +x

: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-postgres-cl-arggonstores}"
MIGRATOR="${MIGRATOR:-github-actions-arggonstores}"
API_LOGIN="${API_LOGIN:-api_db_identity-zte5gyclyjcfe}"

command -v psql >/dev/null || { sudo apt-get update -qq && sudo apt-get install -y -qq postgresql-client >/dev/null; }

if ! token="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv 2>/dev/null)" || [ -z "$token" ]; then
  echo "##vso[task.logissue type=error]Could not get an Entra token for Postgres; PR-B strict gate stopped." >&2
  exit 3
fi
mask() { if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$1"; elif [ "${GITHUB_ACTIONS:-}" = "true" ]; then echo "::add-mask::$1"; fi; }
mask "$token"

export PGPASSWORD="$token" PGSSLMODE=verify-full PGSSLROOTCERT=system PGCONNECT_TIMEOUT=20
host="$PG_SERVER.postgres.database.azure.com"

psql -X -v ON_ERROR_STOP=1 -h "$host" -U "$MIGRATOR" -d stores \
  -v migrator="$MIGRATOR" -v app_member_execute="$API_LOGIN" \
  -f scripts/db/check-app-role.sql

psql -X -v ON_ERROR_STOP=1 -h "$host" -U "$MIGRATOR" -d stores \
  -v migrator="$MIGRATOR" -v api_login="$API_LOGIN" -v app_member_execute="$API_LOGIN" -v strict=1 \
  -f scripts/db/d3-owner-checks.sql
