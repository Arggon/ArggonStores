using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1036 release bridge (Architect memo §1; release plan O3 / §3 item 4): a NULL-only
    /// <c>BEFORE INSERT OR UPDATE</c> trigger on <c>PaymentTransactions</c> that copies
    /// <c>StoreId</c> from the parent <c>EcommerceOrders</c> row (via <c>EcommerceOrderId</c>)
    /// when the writer left it NULL. The master app never writes <c>StoreId</c>, so this keeps
    /// its payment INSERTs passing <c>AddPaymentTransactionStoreId1036</c>'s CHECK (23514) and
    /// <c>ValidatePaymentTransactionStoreId1036</c>'s NOT NULL (23502) until the dev app serves.
    /// It never overrides a supplied <c>StoreId</c> (the composite FK judges it) and fails
    /// closed (RAISE, SQLSTATE 23502) when the parent order is missing or has no store.
    /// <para>
    /// SQL-only: the model snapshot does not change and the target model equals
    /// <c>20261103140000</c>'s. The function is SECURITY INVOKER (runs as the inserting role,
    /// which already has SELECT on <c>EcommerceOrders</c>), has a pinned search_path and an
    /// owner-only ACL (PUBLIC and any default-ACL grantee revoked). Trigger functions are not
    /// EXECUTE-checked when they fire.
    /// </para>
    /// <para>
    /// The ID sits between <c>20261103140000</c> and <c>20261103183115</c> so prod (head
    /// <c>20261023113542</c>) applies it right before M27. That is safe only because prod has not
    /// applied <c>20261103183115</c>. Dev/CI databases already at M27+ apply it out of order, so
    /// the Up is idempotent: <c>ADD COLUMN IF NOT EXISTS</c> (M27's own ADD then no-ops),
    /// <c>CREATE OR REPLACE FUNCTION</c>, <c>DROP TRIGGER IF EXISTS</c> + <c>CREATE TRIGGER</c>.
    /// No <c>UPDATE OF &lt;cols&gt;</c> list, so M27's Down can still drop the column; the body
    /// returns early when the row has no <c>StoreId</c> field (after M27's Down), so a rollback
    /// that stops at this ID does not break payment writes.
    /// </para>
    /// <para>
    /// Down drops the trigger and the function only, never the column (M27 owns it). Removing
    /// the bridge after cutover is a separate forward migration
    /// (<c>task-1036-storeid-fill-trigger-drop</c>).
    /// </para>
    /// </summary>
    public partial class AddPaymentTransactionStoreIdFillTrigger1036 : Migration
    {
        internal const string FunctionName = "payment_transactions_fill_store_id_1036";
        internal const string TriggerName = "trg_payment_transactions_fill_store_id_1036";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Column first so the trigger is valid before M27 runs (brief ACCESS EXCLUSIVE,
            // metadata-only; a no-op on databases already at M27+).
            migrationBuilder.Sql(
                """ALTER TABLE public."PaymentTransactions" ADD COLUMN IF NOT EXISTS "StoreId" uuid NULL;""");

            migrationBuilder.Sql(
                $$"""
                CREATE OR REPLACE FUNCTION public.{{FunctionName}}()
                RETURNS trigger
                LANGUAGE plpgsql
                SECURITY INVOKER
                SET search_path = pg_catalog, public, pg_temp
                AS $fn$
                DECLARE
                    parent_store uuid;
                BEGIN
                    -- Rolled back below M27 (column dropped by M27's Down): nothing to fill.
                    IF NOT (pg_catalog.to_jsonb(NEW) ? 'StoreId') THEN
                        RETURN NEW;
                    END IF;

                    -- NULL-only: never override a StoreId the app supplied (the FKs judge it).
                    IF NEW."StoreId" IS NOT NULL THEN
                        RETURN NEW;
                    END IF;

                    SELECT o."StoreId" INTO parent_store
                      FROM public."EcommerceOrders" o
                     WHERE o."Id" = NEW."EcommerceOrderId";

                    IF parent_store IS NULL THEN
                        -- Fail closed: missing parent order, or parent without a store.
                        -- Never infer from webhooks, charges or any other store.
                        RAISE EXCEPTION '#1036: cannot derive PaymentTransactions.StoreId: parent EcommerceOrder % missing or has no StoreId', NEW."EcommerceOrderId"
                            USING ERRCODE = '23502';
                    END IF;

                    NEW."StoreId" := parent_store;
                    RETURN NEW;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.{{FunctionName}}() FROM PUBLIC;
                """);

            // Owner-only ACL. On prod the migrator's function default ACL still grants EXECUTE to
            // the API login until M57 (20261110140000) removes it, and M57 only revokes on its 10
            // helpers, so revoke here from every non-owner grantee (names come from proacl, none
            // hard-coded). A trigger function needs no EXECUTE for the firing role. Fail closed on
            // any entry this role could not revoke (granted by someone else).
            migrationBuilder.Sql(
                $$"""
                DO $acl$
                DECLARE
                    fn constant regprocedure := 'public.{{FunctionName}}()'::regprocedure;
                    r record;
                    leftover text;
                BEGIN
                    FOR r IN
                        SELECT DISTINCT a.grantee
                          FROM pg_catalog.pg_proc p,
                               pg_catalog.aclexplode(COALESCE(p.proacl, pg_catalog.acldefault('f', p.proowner))) a
                         WHERE p.oid = fn AND a.grantee <> p.proowner AND a.grantee <> 0
                    LOOP
                        EXECUTE pg_catalog.format('REVOKE ALL ON FUNCTION %s FROM %I', fn, pg_catalog.pg_get_userbyid(r.grantee));
                    END LOOP;

                    SELECT pg_catalog.string_agg(
                               CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(a.grantee)::text END
                               || ' (grantor ' || pg_catalog.pg_get_userbyid(a.grantor) || ')', ', ')
                      INTO leftover
                      FROM pg_catalog.pg_proc p,
                           pg_catalog.aclexplode(COALESCE(p.proacl, pg_catalog.acldefault('f', p.proowner))) a
                     WHERE p.oid = fn AND a.grantee <> p.proowner;
                    IF leftover IS NOT NULL THEN
                        RAISE EXCEPTION '#1036: % keeps non-owner EXECUTE entries: %', fn, leftover;
                    END IF;
                END
                $acl$;
                """);

            // BEFORE row triggers run before NOT NULL / CHECK / FK checks. Deliberately no
            // "UPDATE OF <cols>" list: that would make the trigger depend on "StoreId" and break
            // M27's Down (DROP COLUMN) when rolling W4 back to 20261103140000.
            migrationBuilder.Sql(
                $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON public."PaymentTransactions";
                CREATE TRIGGER {TriggerName}
                    BEFORE INSERT OR UPDATE ON public."PaymentTransactions"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.{FunctionName}();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Trigger and function only; the column belongs to AddPaymentTransactionStoreId1036.
            migrationBuilder.Sql(
                $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON public."PaymentTransactions";
                DROP FUNCTION IF EXISTS public.{FunctionName}();
                """);
        }
    }
}
