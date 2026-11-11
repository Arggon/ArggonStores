using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// Security gate on #1218 / issue #1219 (P2, money path): <c>SubscriptionChargeRefundAttempts</c>
    /// granted <c>arggon_app</c> table-level UPDATE with no freeze of money-critical / identity columns.
    /// This migration (1) revokes table-level UPDATE and grants column-scoped UPDATE only on the
    /// state-machine fields, and (2) adds a BEFORE UPDATE trigger that rejects any change to the
    /// identity/money columns (even for the owner/migrator). Required before enabling live MP refunds.
    /// Flags stay off. Reversible: <c>Down</c> drops the trigger and restores the pre-1219 table grant.
    /// </summary>
    public partial class FreezeSubscriptionChargeRefundAttempts1219 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                -- #1219: app may only UPDATE the state machine; money/identity columns are immutable.
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionChargeRefundAttempts" FROM arggon_app;
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionChargeRefundAttempts" TO arggon_app;
                        GRANT UPDATE ("Status", "MpRefundId", "ErrorCode", "UpdatedAt",
                                      "RequestedAt", "SettledAt", "FailureCount")
                            ON TABLE public."SubscriptionChargeRefundAttempts" TO arggon_app;
                        REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionChargeRefundAttempts" FROM arggon_app;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql(
                """
                -- Defense in depth beyond the grants: block identity/money rewrites for every caller.
                CREATE OR REPLACE FUNCTION public.platform_subscription_charge_refund_attempt_freeze_columns()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."Id" IS DISTINCT FROM NEW."Id"
                       OR OLD."StoreId" IS DISTINCT FROM NEW."StoreId"
                       OR OLD."SubscriptionChargeId" IS DISTINCT FROM NEW."SubscriptionChargeId"
                       OR OLD."CancellationRequestId" IS DISTINCT FROM NEW."CancellationRequestId"
                       OR OLD."ProviderPaymentId" IS DISTINCT FROM NEW."ProviderPaymentId"
                       OR OLD."IdempotencyKey" IS DISTINCT FROM NEW."IdempotencyKey"
                       OR OLD."AmountArs" IS DISTINCT FROM NEW."AmountArs"
                       OR OLD."CreatedAt" IS DISTINCT FROM NEW."CreatedAt"
                    THEN
                        RAISE EXCEPTION 'SubscriptionChargeRefundAttempts money/identity columns are immutable after insert'
                            USING ERRCODE = '42501';
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_charge_refund_attempt_freeze_columns() FROM PUBLIC;

                DROP TRIGGER IF EXISTS trg_subscription_charge_refund_attempts_freeze_columns
                    ON public."SubscriptionChargeRefundAttempts";
                CREATE TRIGGER trg_subscription_charge_refund_attempts_freeze_columns
                    BEFORE UPDATE ON public."SubscriptionChargeRefundAttempts"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_charge_refund_attempt_freeze_columns();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_subscription_charge_refund_attempts_freeze_columns
                    ON public."SubscriptionChargeRefundAttempts";
                DROP FUNCTION IF EXISTS public.platform_subscription_charge_refund_attempt_freeze_columns();
                """);

            migrationBuilder.Sql(
                """
                -- Restore the pre-1219 grant shape (table-level UPDATE; DELETE/TRUNCATE still revoked).
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionChargeRefundAttempts" FROM arggon_app;
                        GRANT UPDATE ON TABLE public."SubscriptionChargeRefundAttempts" TO arggon_app;
                    END IF;
                END $$;
                """);
        }
    }
}
