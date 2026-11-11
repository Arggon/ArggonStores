using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1036 follow-up (task-1036-storeid-fill-trigger-drop; release plan O3): forward-only
    /// removal of the temporary NULL-only <c>StoreId</c> fill bridge created by
    /// <c>20261103180000_AddPaymentTransactionStoreIdFillTrigger1036</c>, once the dev app (which
    /// always writes <c>PaymentTransactions."StoreId"</c>) serves after the Day C cutover and the
    /// prod smoke is green.
    /// <para>
    /// Ships in the FIRST release after the cutover, never in the W3T/W4 release that introduced
    /// the bridge: the ID sorts after the release head
    /// <c>20261110140000_RevokeNonAppDefinerExecute1291</c>, so the current/finished release's
    /// bundle and waves can never pick it up.
    /// </para>
    /// <para>
    /// SQL-only: the model snapshot does not change and the target model equals the tip's (the
    /// Designer is the tip Designer with the class and migration ID renamed — PR #1199 precedent).
    /// The Up is idempotent (<c>IF EXISTS</c>): a re-run with the trigger/function already gone is
    /// a no-op. No column or constraint changes: <c>"StoreId"</c> stays NOT NULL and the composite
    /// FK <c>FK_PaymentTransactions_EcommerceOrders_Id_StoreId</c> stays in force, so after this
    /// drop an INSERT without <c>StoreId</c> fails closed on NOT NULL (SQLSTATE 23502).
    /// </para>
    /// <para>
    /// Down recreates the function and trigger exactly as the original Up does (same plpgsql body,
    /// SECURITY INVOKER, pinned search_path, owner-only ACL, <c>BEFORE INSERT OR UPDATE ... FOR
    /// EACH ROW</c>, no <c>UPDATE OF</c> column list) for rollback fidelity. The original migration
    /// is never edited.
    /// </para>
    /// </summary>
    public partial class DropPaymentTransactionStoreIdFillTrigger1036 : Migration
    {
        // The bridge migration owns the object names; reusing them keeps Up/Down and the rollback
        // recreation in lockstep with what 20261103180000 actually created.
        internal const string FunctionName = AddPaymentTransactionStoreIdFillTrigger1036.FunctionName;
        internal const string TriggerName = AddPaymentTransactionStoreIdFillTrigger1036.TriggerName;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Idempotent: metadata-only drop (brief ACCESS EXCLUSIVE on the trigger). The bridge is
            // gone on the first apply; a re-run is a no-op. Never touches "StoreId" or its FKs.
            migrationBuilder.Sql(
                $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON public."PaymentTransactions";
                DROP FUNCTION IF EXISTS public.{FunctionName}();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Byte-for-byte the 20261103180000 Up function (NULL-only fill from the parent order,
            // fail closed with 23502 when the parent is missing or has no store).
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

            // Owner-only ACL, exactly as the original Up: revoke every non-owner grantee from
            // proacl (including the migrator's default-ACL grantee on prod) and fail closed on any
            // entry this role could not revoke.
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

            // BEFORE row trigger runs before NOT NULL / CHECK / FK checks. Deliberately no
            // "UPDATE OF <cols>" list, same as the original: the trigger stays independent of
            // "StoreId" so M27's Down (DROP COLUMN) keeps working.
            migrationBuilder.Sql(
                $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON public."PaymentTransactions";
                CREATE TRIGGER {TriggerName}
                    BEFORE INSERT OR UPDATE ON public."PaymentTransactions"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.{FunctionName}();
                """);
        }
    }
}
