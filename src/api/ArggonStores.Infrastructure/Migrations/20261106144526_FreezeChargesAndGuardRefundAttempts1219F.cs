using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1219 follow-up / Security-Data gate on #1231 (remaining money-path flag-on blocker):
    /// (1) <c>SubscriptionCharges</c> table-level UPDATE narrowed to the 3 columns the app writes
    /// (<c>RefundPending</c>, <c>NcPending</c>, <c>UpdatedAt</c>) + BEFORE UPDATE freeze of the
    /// money/identity columns; (2) BEFORE INSERT guard so a refund attempt must match its parent
    /// charge (same Store/ProviderPaymentId/derived IdempotencyKey, 0 &lt; AmountArs ≤ charge amount)
    /// and the charge must be Approved + RefundPending — a forged attempt row can no longer be read
    /// by the refund sweep. Flags stay off. Reversible Down restores the pre-follow-up grant shape.
    /// </summary>
    public partial class FreezeChargesAndGuardRefundAttempts1219F : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                -- App may only move the refund/NC flags and the row timestamp.
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionCharges" FROM arggon_app;
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionCharges" TO arggon_app;
                        GRANT UPDATE ("RefundPending", "NcPending", "UpdatedAt")
                            ON TABLE public."SubscriptionCharges" TO arggon_app;
                        REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionCharges" FROM arggon_app;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql(
                """
                -- Money/identity columns are immutable after insert (owner/migrator included).
                CREATE OR REPLACE FUNCTION public.platform_subscription_charge_freeze_columns()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."Id" IS DISTINCT FROM NEW."Id"
                       OR OLD."StoreId" IS DISTINCT FROM NEW."StoreId"
                       OR OLD."StoreSubscriptionId" IS DISTINCT FROM NEW."StoreSubscriptionId"
                       OR OLD."PlanId" IS DISTINCT FROM NEW."PlanId"
                       OR OLD."AmountArs" IS DISTINCT FROM NEW."AmountArs"
                       OR OLD."Currency" IS DISTINCT FROM NEW."Currency"
                       OR OLD."ProviderPaymentId" IS DISTINCT FROM NEW."ProviderPaymentId"
                       OR OLD."Status" IS DISTINCT FROM NEW."Status"
                       OR OLD."Gmv90Ars" IS DISTINCT FROM NEW."Gmv90Ars"
                       OR OLD."WindowStart" IS DISTINCT FROM NEW."WindowStart"
                       OR OLD."WindowEnd" IS DISTINCT FROM NEW."WindowEnd"
                       OR OLD."CreatedAt" IS DISTINCT FROM NEW."CreatedAt"
                    THEN
                        RAISE EXCEPTION 'SubscriptionCharges money/identity columns are immutable after insert'
                            USING ERRCODE = '42501';
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_charge_freeze_columns() FROM PUBLIC;

                DROP TRIGGER IF EXISTS trg_subscription_charge_freeze_columns
                    ON public."SubscriptionCharges";
                CREATE TRIGGER trg_subscription_charge_freeze_columns
                    BEFORE UPDATE ON public."SubscriptionCharges"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_charge_freeze_columns();
                """);

            migrationBuilder.Sql(
                """
                -- Insert-time integrity: a refund attempt must be derived from its parent charge.
                CREATE OR REPLACE FUNCTION public.platform_subscription_charge_refund_attempt_guard_insert()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    parent record;
                BEGIN
                    SELECT "Id", "StoreId", "ProviderPaymentId", "AmountArs", "Status", "RefundPending"
                    INTO parent
                    FROM public."SubscriptionCharges"
                    WHERE "Id" = NEW."SubscriptionChargeId";

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'refund attempt references a missing charge %', NEW."SubscriptionChargeId"
                            USING ERRCODE = '23503';
                    END IF;

                    IF parent."Status" IS DISTINCT FROM 'Approved' OR parent."RefundPending" IS NOT TRUE THEN
                        RAISE EXCEPTION 'refund attempt requires an Approved charge flagged RefundPending'
                            USING ERRCODE = '42501';
                    END IF;

                    IF NEW."StoreId" IS DISTINCT FROM parent."StoreId"
                       OR NEW."ProviderPaymentId" IS DISTINCT FROM parent."ProviderPaymentId"
                       OR NEW."IdempotencyKey" IS DISTINCT FROM ('arrep-refund:' || replace(lower(parent."Id"::text), '-', ''))
                       OR NEW."AmountArs" IS DISTINCT FROM parent."AmountArs"
                    THEN
                        RAISE EXCEPTION 'refund attempt does not match its parent charge (store/provider/idempotency/amount)'
                            USING ERRCODE = '42501';
                    END IF;

                    -- The sweep trusts an existing row's state, so a new attempt must be created in
                    -- the initial Pending state only (SubscriptionChargeRefundAttempt.CreatePending):
                    -- otherwise a first row inserted as Succeeded would suppress the MP call and
                    -- falsify the decided constancia, and a Failed-at-cap row would block the refund.
                    IF NEW."Status" IS DISTINCT FROM 0
                       OR NEW."MpRefundId" IS NOT NULL
                       OR NEW."RequestedAt" IS NOT NULL
                       OR NEW."SettledAt" IS NOT NULL
                       OR NEW."FailureCount" IS DISTINCT FROM 0
                       OR NEW."ErrorCode" IS NOT NULL
                    THEN
                        RAISE EXCEPTION 'refund attempt must be inserted in the initial Pending state'
                            USING ERRCODE = '42501';
                    END IF;

                    RETURN NEW;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_charge_refund_attempt_guard_insert() FROM PUBLIC;

                DROP TRIGGER IF EXISTS trg_subscription_charge_refund_attempt_guard_insert
                    ON public."SubscriptionChargeRefundAttempts";
                CREATE TRIGGER trg_subscription_charge_refund_attempt_guard_insert
                    BEFORE INSERT ON public."SubscriptionChargeRefundAttempts"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_charge_refund_attempt_guard_insert();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_subscription_charge_refund_attempt_guard_insert
                    ON public."SubscriptionChargeRefundAttempts";
                DROP FUNCTION IF EXISTS public.platform_subscription_charge_refund_attempt_guard_insert();

                DROP TRIGGER IF EXISTS trg_subscription_charge_freeze_columns
                    ON public."SubscriptionCharges";
                DROP FUNCTION IF EXISTS public.platform_subscription_charge_freeze_columns();
                """);

            migrationBuilder.Sql(
                """
                -- Restore the pre-follow-up grant shape (table-level UPDATE).
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionCharges" FROM arggon_app;
                        GRANT UPDATE ON TABLE public."SubscriptionCharges" TO arggon_app;
                    END IF;
                END $$;
                """);
        }
    }
}
