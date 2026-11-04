using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1187 (Architect H11 / Reviewer L-x1 / QA r5 Medium from #1170): arggon_app has table-level
    /// INSERT on both attempt tables, so it could supply <c>CreatedXactId</c> explicitly and pre-seed a
    /// predicted xid that a later release trigger would trust. A BEFORE INSERT trigger now always
    /// overwrites <c>NEW."CreatedXactId"</c> with <c>pg_current_xact_id()</c>, whatever the app sends.
    /// </summary>
    public partial class ForceAttemptCreatedXactId1187 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_attempt_force_created_xact_id()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    -- Never trust a caller-supplied value: the release triggers compare this to
                    -- pg_current_xact_id() for the same-transaction audit check.
                    NEW."CreatedXactId" := pg_current_xact_id();
                    RETURN NEW;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_attempt_force_created_xact_id() FROM PUBLIC;

                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_attempts_force_created_xact_id
                    ON public."PlatformSubscriptionInvoiceAttempts";
                CREATE TRIGGER trg_platform_subscription_invoice_attempts_force_created_xact_id
                    BEFORE INSERT
                    ON public."PlatformSubscriptionInvoiceAttempts"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_attempt_force_created_xact_id();

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_attempts_force_created_xact_id
                    ON public."PlatformSubscriptionCreditNoteAttempts";
                CREATE TRIGGER trg_platform_subscription_credit_note_attempts_force_created_xact_id
                    BEFORE INSERT
                    ON public."PlatformSubscriptionCreditNoteAttempts"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_attempt_force_created_xact_id();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_attempts_force_created_xact_id
                    ON public."PlatformSubscriptionCreditNoteAttempts";
                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_attempts_force_created_xact_id
                    ON public."PlatformSubscriptionInvoiceAttempts";
                DROP FUNCTION IF EXISTS public.platform_subscription_attempt_force_created_xact_id();
                """);
        }
    }
}
