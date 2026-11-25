#!/usr/bin/env bash
set -euo pipefail
set +x

: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-postgres-cl-arggonstores}"
LOGIN="${API_DB_LOGIN:-api_db_identity-zte5gyclyjcfe}"
APP_ROLE="${API_DB_APP_ROLE:-arggon_app}"
PGUSER="${PGUSER:-github-actions-arggonstores}"

command -v psql >/dev/null || { sudo apt-get update -qq && sudo apt-get install -y -qq postgresql-client >/dev/null; }

if ! token="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv 2>/dev/null)" || [ -z "$token" ]; then
  echo "##vso[task.logissue type=error]Could not get an Entra token for Postgres; principal creation stopped." >&2
  exit 3
fi

host="$PG_SERVER.postgres.database.azure.com"
export PGPASSWORD="$token" PGSSLMODE=verify-full PGSSLROOTCERT=system PGCONNECT_TIMEOUT=20

psql -X -v ON_ERROR_STOP=1 -h "$host" -U "$PGUSER" -d postgres <<SQL
DO \$\$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$LOGIN') THEN
        PERFORM pgaadauth_create_principal('$LOGIN', false, false);
    END IF;
END
\$\$;
SELECT rolname, rolsuper, rolcreaterole, rolinherit FROM pg_roles WHERE rolname = '$LOGIN';
SQL

psql -X -v ON_ERROR_STOP=1 -h "$host" -U "$PGUSER" -d stores <<SQL
GRANT $APP_ROLE TO "$LOGIN";
SELECT pg_has_role('$LOGIN', '$APP_ROLE', 'MEMBER') AS app_member;
SQL
