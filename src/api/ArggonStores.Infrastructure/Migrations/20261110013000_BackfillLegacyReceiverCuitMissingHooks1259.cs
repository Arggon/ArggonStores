using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{












    public partial class BackfillLegacyReceiverCuitMissingHooks1259 : Migration
    {


        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE PROCEDURE public.backfill_legacy_receiver_cuit_missing_hooks_1259(p_store_id uuid DEFAULT NULL)
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $proc$
                DECLARE
                    r RECORD;
                    v_moved integer;
                    v_correlation uuid := gen_random_uuid();
                BEGIN
                    PERFORM set_config('lock_timeout', '5s', true);

                    FOR r IN
                        SELECT h."Id", h."StoreId"
                        FROM public."SubscriptionInvoiceHooks" AS h
                        WHERE h."Status" = 2
                          AND h."LastErrorCode" = 'RECEIVER_CUIT_MISSING'
                          AND h."FiscalDocumentId" IS NULL
                          AND (p_store_id IS NULL OR h."StoreId" = p_store_id)
                          AND NOT EXISTS (
                              SELECT 1
                              FROM public."PlatformSubscriptionInvoices" AS i
                              WHERE i."SubscriptionInvoiceHookId" = h."Id")
                        ORDER BY h."StoreId", h."Id"
                    LOOP
                        UPDATE public."SubscriptionInvoiceHooks" AS h
                        SET "Status" = 3,
                            "UpdatedAt" = clock_timestamp()
                        WHERE h."Id" = r."Id"
                          AND h."StoreId" = r."StoreId"
                          AND h."Status" = 2
                          AND h."LastErrorCode" = 'RECEIVER_CUIT_MISSING'
                          AND h."FiscalDocumentId" IS NULL
                          AND NOT EXISTS (
                              SELECT 1
                              FROM public."PlatformSubscriptionInvoices" AS i
                              WHERE i."SubscriptionInvoiceHookId" = h."Id");

                        GET DIAGNOSTICS v_moved = ROW_COUNT;
                        IF v_moved = 1 THEN
                            INSERT INTO public."PlatformAudits"
                                ("Id", "AtUtc", "ActorOid", "ActorTid", "Action", "ResourceType", "ResourceId",
                                 "AuthTime", "AmrSummary", "AcrsSummary", "Reason", "CorrelationId",
                                 "BeforeJson", "AfterJson")
                            VALUES
                                (gen_random_uuid(),
                                 clock_timestamp(),
                                 'migration-1259-legacy-needs-receptor',
                                 'arggonstores-migration',
                                 'billing.hook.legacy-needs-receptor-backfill',
                                 'SubscriptionInvoiceHook',
                                 r."Id"::text,
                                 NULL,
                                 NULL,
                                 NULL,
                                 'legacy RECEIVER_CUIT_MISSING backfill Failed→NeedsReceptor',
                                 v_correlation,
                                 jsonb_build_object(
                                     'status', 2,
                                     'lastErrorCode', 'RECEIVER_CUIT_MISSING',
                                     'storeId', r."StoreId",
                                     'hookId', r."Id"),
                                 jsonb_build_object(
                                     'status', 3,
                                     'lastErrorCode', 'RECEIVER_CUIT_MISSING',
                                     'storeId', r."StoreId",
                                     'hookId', r."Id"));
                        END IF;
                    END LOOP;
                END
                $proc$;

                REVOKE ALL ON PROCEDURE public.backfill_legacy_receiver_cuit_missing_hooks_1259(uuid) FROM PUBLIC;
                """);

            migrationBuilder.Sql(
                "CALL public.backfill_legacy_receiver_cuit_missing_hooks_1259(NULL);");

            migrationBuilder.Sql(
                """DROP PROCEDURE IF EXISTS public.backfill_legacy_receiver_cuit_missing_hooks_1259(uuid);""");
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {




            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """DROP PROCEDURE IF EXISTS public.backfill_legacy_receiver_cuit_missing_hooks_1259(uuid);""");
        }
    }
}
