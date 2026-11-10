using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1259 / #974: one-shot move of legacy Failed + RECEIVER_CUIT_MISSING hooks to
    /// NeedsReceptor (Status 3) after #1266 landed the state machine. No runtime
    /// Failed→NeedsReceptor path. Each UPDATE is scoped by hook Id + StoreId. Rows
    /// with a FiscalDocumentId or a linked PlatformSubscriptionInvoices row (reserved
    /// CbteNro, CAE, or any invoice) are left Failed. Each moved row gets one
    /// PlatformAudits record (reason: legacy RECEIVER_CUIT_MISSING backfill). Idempotent:
    /// already-moved rows (Status 3) are not matched, so a re-apply writes no second
    /// audit. The procedure is dropped at the end of Up. Down is a documented no-op
    /// (must not UPDATE hook Status, so #1266's 55000 guard still holds). lock_timeout 5s.
    /// Parent: 20261110002435_AddStoreReceptorProfile974.
    /// </summary>
    public partial class BackfillLegacyReceiverCuitMissingHooks1259 : Migration
    {

        /// <inheritdoc />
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Documented no-op: must not UPDATE hook Status. Status 3 rows (including
            // those this backfill moved) stay Status 3 so Down of 20261110002435 still
            // raises 55000. The procedure is already dropped at the end of Up.
            // PlatformAudits is append-only: Down leaves the backfill rows in place.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """DROP PROCEDURE IF EXISTS public.backfill_legacy_receiver_cuit_missing_hooks_1259(uuid);""");
        }
    }
}
