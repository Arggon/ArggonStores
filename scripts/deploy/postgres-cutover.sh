#!/usr/bin/env bash
# ADR-0013 cutover: freeze the API, dump/restore the prod database from the Brazil South server to
# the Chile Central server, recreate the non-owner app role, compare row counts and run the
# table-owner gate. Runs INSIDE the deploy job (Azure-hosted: the servers' firewall only allows
# Azure services and the deploy principal is an Entra admin on both servers).
#
# Only for the production window: the variable group must already point at the new server
# (PG_SERVER / POSTGRES_EXISTING_SERVER) and the operator has started it. On failure the active
# API revisions are reactivated; on success the API stays frozen and the deploy steps that follow
# bring it back up on the new database.
set -euo pipefail

: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
case "$(printf '%s' "${MIGRATE_ONLY:-false}" | tr '[:upper:]' '[:lower:]')" in
  true) echo "##vso[task.logissue type=error]postgresCutover cannot run with migrateOnly" >&2; exit 1 ;;
esac
OLD_SERVER="${OLD_SERVER:-postgres-zte5gyclyjcfe}"
NEW_SERVER="${NEW_SERVER:-postgres-cl-arggonstores}"
PG_DATABASE="${PG_DATABASE:-stores}"
command -v az >/dev/null || { echo "az not found" >&2; exit 1; }
command -v psql >/dev/null || { sudo apt-get update -qq && sudo apt-get install -y -qq postgresql-client >/dev/null; }

[[ "$NEW_SERVER" =~ ^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$ ]] || { echo "##vso[task.logissue type=error]NEW_SERVER is not a server name: '$NEW_SERVER'" >&2; exit 1; }

mask() { echo "##vso[task.setsecret]$1"; }
token="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)"
[ -n "$token" ] || { echo "##vso[task.logissue type=error]No Entra token for Postgres" >&2; exit 1; }
mask "$token"
oid="$(cut -d. -f2 <<<"$token" | tr '_-' '/+' | { b="$(cat)"; while [ $(( ${#b} % 4 )) -ne 0 ]; do b="$b="; done; printf '%s' "$b"; } | base64 -d 2>/dev/null | jq -r '.oid // empty' 2>/dev/null || true)"
[ -n "$oid" ] || { echo "##vso[task.logissue type=error]Entra token has no oid claim" >&2; exit 1; }
admin_of() {
  az postgres flexible-server microsoft-entra-admin list -g "$AZURE_RESOURCE_GROUP" -s "$1" \
    --query "[?objectId=='$oid'].principalName | [0]" -o tsv 2>/dev/null || true
}
user="$(admin_of "$OLD_SERVER")"; [ -n "$user" ] && [ "$user" != "None" ] || { echo "##vso[task.logissue type=error]The deploy principal is not an Entra admin on $OLD_SERVER" >&2; exit 1; }
new_user="$(admin_of "$NEW_SERVER")"; [ -n "$new_user" ] && [ "$new_user" != "None" ] || { echo "##vso[task.logissue type=error]The deploy principal is not an Entra admin on $NEW_SERVER" >&2; exit 1; }

echo "== Ensure $NEW_SERVER is Ready"
state="$(az postgres flexible-server show -g "$AZURE_RESOURCE_GROUP" -n "$NEW_SERVER" --query state -o tsv)"
if [ "$state" != "Ready" ]; then
  az postgres flexible-server start -g "$AZURE_RESOURCE_GROUP" -n "$NEW_SERVER" -o none
  for _ in $(seq 1 40); do
    state="$(az postgres flexible-server show -g "$AZURE_RESOURCE_GROUP" -n "$NEW_SERVER" --query state -o tsv)"
    [ "$state" = "Ready" ] && break; sleep 15
  done
  [ "$state" = "Ready" ] || { echo "##vso[task.logissue type=error]$NEW_SERVER did not become Ready (state: $state)" >&2; exit 1; }
fi

OLDHOST="$OLD_SERVER.postgres.database.azure.com"; NEWHOST="$NEW_SERVER.postgres.database.azure.com"
q() { PGPASSWORD="$token" PGUSER="$user" PGSSLMODE=require psql -X -v ON_ERROR_STOP=1 "$@"; }

echo "== Freeze the API (deactivate active revisions; reactivated below on failure)"
mapfile -t active < <(az containerapp revision list -g "$AZURE_RESOURCE_GROUP" -n api --query "[?properties.active].name" -o tsv)
frozen=1
on_err() { if [ "$frozen" = 1 ] && [ "${#active[@]}" -gt 0 ]; then echo "!! restoring API revisions: ${active[*]}" >&2; for r in "${active[@]}"; do az containerapp revision activate -g "$AZURE_RESOURCE_GROUP" -n api --revision "$r" -o none || true; done; fi; }
trap on_err ERR
for r in "${active[@]}"; do echo "  deactivate $r"; az containerapp revision deactivate -g "$AZURE_RESOURCE_GROUP" -n api --revision "$r" -o none; done
[ "${#active[@]}" -gt 0 ] || echo "  (no active revision was serving)"

echo "== Dump -> restore ($OLDHOST -> $NEWHOST/$PG_DATABASE)"
PGPASSWORD="$token" PGUSER="$user" PGSSLMODE=require pg_dump -h "$OLDHOST" -d "$PG_DATABASE" -Fc \
  | PGPASSWORD="$token" PGUSER="$user" PGSSLMODE=require pg_restore -h "$NEWHOST" -d "$PG_DATABASE" --clean --if-exists --no-owner --no-acl

echo "== Recreate the non-owner role arggon_app (same SQL as migration 20261024180000)"
q -h "$NEWHOST" -d "$PG_DATABASE" <<'SQL'
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
    CREATE ROLE arggon_app NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
  END IF;
EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
END
$$;
GRANT USAGE ON SCHEMA public TO arggon_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO arggon_app;
REVOKE UPDATE, DELETE ON TABLE public."OrderAttentionHistory" FROM arggon_app;
REVOKE INSERT, UPDATE, DELETE ON TABLE public."__EFMigrationsHistory" FROM arggon_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON ALL TABLES IN SCHEMA public FROM arggon_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO arggon_app;
ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT ON TABLES TO arggon_app;
ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO arggon_app;
SQL

echo "== Row-count sanity (old vs new)"
tables="$(q -h "$NEWHOST" -d "$PG_DATABASE" -At -c "SELECT tablename FROM pg_tables WHERE schemaname='public' ORDER BY 1")"
mismatch=0
for t in $tables; do
  old="$(q -h "$OLDHOST" -d "$PG_DATABASE" -At -c "SELECT count(*) FROM public.\"$t\"")"
  new="$(q -h "$NEWHOST" -d "$PG_DATABASE" -At -c "SELECT count(*) FROM public.\"$t\"")"
  if [ "$old" != "$new" ]; then echo "  MISMATCH $t old=$old new=$new" >&2; mismatch=1; else echo "  ok $t=$new"; fi
done
[ "$mismatch" = 0 ] || { echo "##vso[task.logissue type=error]Row-count mismatch after restore; API stays frozen for rollback" >&2; exit 1; }

echo "== Table-owner gate on $NEW_SERVER"
PG_SERVER="$NEW_SERVER" AZURE_RESOURCE_GROUP="$AZURE_RESOURCE_GROUP" scripts/deploy/check-table-owners.sh

frozen=0
echo "== Cutover data step OK: $PG_DATABASE is on $NEW_SERVER; API frozen until the deploy step activates the new revision."
