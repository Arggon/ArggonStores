using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
































    public partial class AddPaymentTransactionStoreIdFillTrigger1036 : Migration
    {
        internal const string FunctionName = "payment_transactions_fill_store_id_1036";
        internal const string TriggerName = "trg_payment_transactions_fill_store_id_1036";


        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");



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




            migrationBuilder.Sql(
                $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON public."PaymentTransactions";
                CREATE TRIGGER {TriggerName}
                    BEFORE INSERT OR UPDATE ON public."PaymentTransactions"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.{FunctionName}();
                """);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");


            migrationBuilder.Sql(
                $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON public."PaymentTransactions";
                DROP FUNCTION IF EXISTS public.{FunctionName}();
                """);
        }
    }
}
