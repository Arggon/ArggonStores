#!/usr/bin/env bash
set -euo pipefail
set +x

: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-postgres-cl-arggonstores}"
MIGRATOR="${MIGRATOR:-github-actions-arggonstores}"

command -v psql >/dev/null || { sudo apt-get update -qq && sudo apt-get install -y -qq postgresql-client >/dev/null; }

if ! token="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv 2>/dev/null)" || [ -z "$token" ]; then
  echo "##vso[task.logissue type=error]Could not get an Entra token for Postgres; revoke stopped." >&2
  exit 3
fi
mask() { if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$1"; elif [ "${GITHUB_ACTIONS:-}" = "true" ]; then echo "::add-mask::$1"; fi; }
mask "$token"

export PGPASSWORD="$token" PGSSLMODE=verify-full PGSSLROOTCERT=system PGCONNECT_TIMEOUT=20
host="$PG_SERVER.postgres.database.azure.com"

psql -X -v ON_ERROR_STOP=1 -h "$host" -U "$MIGRATOR" -d stores <<'SQL'
BEGIN;
SET LOCAL lock_timeout = '5s';
CREATE TEMP TABLE saved_col_updates ON COMMIT DROP AS
SELECT c.relname AS table_name, a.attname AS column_name
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
CROSS JOIN LATERAL aclexplode(a.attacl) x
WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
  AND x.grantee = 'arggon_app'::regrole AND x.privilege_type = 'UPDATE';
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."EmailSendRecords" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."FiscalArchiveBillingCharges" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."FiscalArchiveBillingEvents" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."FiscalArchiveMpPayments" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."MerchantAgreementAcceptances" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."MerchantAgreementDocuments" FROM arggon_app;
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."MonotributoTripwireAudits" FROM arggon_app;
REVOKE DELETE, INSERT ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."OperationalPurgeStepAudits" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."OrderAttentionHistory" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."PlatformAudits" FROM arggon_app;
REVOKE DELETE, INSERT, TRUNCATE, UPDATE ON TABLE public."PlatformFiscalIssuers" FROM arggon_app;
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."PlatformSubscriptionCreditNoteAttempts" FROM arggon_app;
REVOKE DELETE, TRUNCATE ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."PlatformSubscriptionInvoiceAttempts" FROM arggon_app;
REVOKE DELETE, TRUNCATE ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."StoreLegalHoldEvents" FROM arggon_app;
REVOKE DELETE ON TABLE public."StoreOperationalPurgeStates" FROM arggon_app;
REVOKE DELETE, UPDATE ON TABLE public."StoreSubscriptionEvents" FROM arggon_app;
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."SubscriptionCancellationRequests" FROM arggon_app;
REVOKE DELETE, TRUNCATE ON TABLE public."SubscriptionChargeRefundAttempts" FROM arggon_app;
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."SubscriptionConstanciaDeliveries" FROM arggon_app;
REVOKE DELETE, TRUNCATE, UPDATE ON TABLE public."SubscriptionConstanciaRetentionEvents" FROM arggon_app;
REVOKE DELETE, TRUNCATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
REVOKE DELETE, INSERT, UPDATE ON TABLE public."__EFMigrationsHistory" FROM arggon_app;
DO $$
DECLARE rec RECORD;
BEGIN
    FOR rec IN SELECT table_name, column_name FROM saved_col_updates LOOP
        EXECUTE format('GRANT UPDATE (%I) ON TABLE public.%I TO arggon_app', rec.column_name, rec.table_name);
    END LOOP;
END
$$;
COMMIT;
SQL
