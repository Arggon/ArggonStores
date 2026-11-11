using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1188 (#974 follow-up, Architect H12 on #1170): drop the redundant single-column
    /// <c>IX_PlatformSubscriptionInvoiceAttempts_InvoiceId</c>. Every InvoiceId lookup on this table
    /// is an equality on InvoiceId (FK RESTRICT checks from <c>PlatformSubscriptionInvoices(Id, StoreId)</c>,
    /// the release-audit trigger <c>WHERE "InvoiceId" = … AND "StoreId" = …</c>, the
    /// <c>ON CONFLICT ("InvoiceId", "AttemptKey")</c> insert), all served by indexes that lead with InvoiceId.
    /// <para>
    /// The EF model (snapshot since <c>20261104130200</c>) already carries the FK-convention composite
    /// <c>IX_PlatformSubscriptionInvoiceAttempts_InvoiceId_StoreId</c>, but no migration ever created it
    /// (M1 was edited to the composite FK after its CreateIndex list was written), so the DB only had
    /// <c>UQ_PlatformSubInvAtt_Invoice_AttemptKey</c> + the single-column index. Build the composite
    /// first so the DB matches the model and FK lookups stay covered on both columns (same shape as the
    /// credit-note attempts table after #1170), then drop the single-column index.
    /// </para>
    /// Both steps run CONCURRENTLY outside the migration transaction with <c>lock_timeout = 5s</c>;
    /// an INVALID leftover from an interrupted build is renamed and dropped first, and the migration
    /// fails closed if the composite is missing/INVALID afterwards. Down restores the previous index set.
    /// No flags; no data change.
    /// </summary>
    public partial class DropRedundantInvoiceAttemptsInvoiceIdIndex1188 : Migration
    {
        private const string Composite = "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId_StoreId";
        private const string Single = "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            DropInvalidLeftover(migrationBuilder, Composite, "PlatSubInvAtt_InvoiceId_StoreId_inv1188");
            migrationBuilder.Sql(
                $"""
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "{Composite}"
                    ON public."PlatformSubscriptionInvoiceAttempts" ("InvoiceId", "StoreId");
                """,
                suppressTransaction: true);
            RequireValid(migrationBuilder, Composite);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS public."{Single}";""",
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            DropInvalidLeftover(migrationBuilder, Single, "PlatSubInvAtt_InvoiceId_inv1188");
            migrationBuilder.Sql(
                $"""
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "{Single}"
                    ON public."PlatformSubscriptionInvoiceAttempts" ("InvoiceId");
                """,
                suppressTransaction: true);
            RequireValid(migrationBuilder, Single);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS public."{Composite}";""",
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        // Repo #786/#1080/#745 precedent: CREATE ... IF NOT EXISTS would skip an INVALID same-named
        // index and the fail-closed guard would wedge every re-run until a manual DROP.
        private static void DropInvalidLeftover(MigrationBuilder migrationBuilder, string index, string parkedName)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public'
                          AND c.relname = '{index}'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX public.%I RENAME TO %I', r.relname, '{parkedName}');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS public."{parkedName}";""",
                suppressTransaction: true);
        }

        private static void RequireValid(MigrationBuilder migrationBuilder, string index)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public' AND c.relname = '{index}' AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#1188 index % missing or INVALID after CREATE INDEX CONCURRENTLY', '{index}';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
        }
    }
}
