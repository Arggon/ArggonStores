#!/bin/bash
set -euo pipefail

psql -v ON_ERROR_STOP=1 --username postgres --dbname "$POSTGRES_DB" \
    --set="db=$POSTGRES_DB" \
    --set="owner=arggonstores_owner" --set="owner_password=$POSTGRES_OWNER_PASSWORD" \
    --set="app_role=arggon_app" \
    --set="app_login=arggonstores_app" --set="app_password=$POSTGRES_APP_PASSWORD" <<'EOSQL'
SELECT format('CREATE ROLE %I LOGIN CREATEDB CREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L', :'owner', :'owner_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'owner') \gexec

ALTER DATABASE :"db" OWNER TO :"owner";

SET ROLE :"owner";

SELECT 'CREATE ROLE ' || :'app_role' || ' NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_role') \gexec

SELECT format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L', :'app_login', :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_login') \gexec

SELECT format('GRANT %I TO %I WITH INHERIT TRUE', :'app_role', :'app_login')
WHERE NOT pg_has_role(:'app_login', :'app_role', 'MEMBER') \gexec
EOSQL
