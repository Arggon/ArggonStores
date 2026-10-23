using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #759 indexes, in their own migration so they are built CONCURRENTLY (outside a
    /// transaction) without blocking writes (ArggonStores Data).
    /// The SQL is frozen as literals (Reviewer low): editing PaymentIdIndexes later must not
    /// change what this already-applied migration means. PaymentIdIndexes mirrors it for the
    /// job and the health check.
    /// Security R2-P2-1 / Data L8: the whole sequence runs under lock_timeout and the session
    /// advisory lock shared with the backfill job (PaymentIdIndexes.AdvisoryLockKey), and
    /// aborts if another CREATE INDEX is in progress on the tables. This migration only runs
    /// while it is not recorded as applied, so any existing copy is leftover from an earlier
    /// failed attempt: it is dropped with a top-level DROP INDEX CONCURRENTLY and rebuilt,
    /// then asserted valid (the migration fails loudly otherwise). Prod applies migrations as
    /// a separate step before the job and the app rollout (runbook, #734).
    /// </summary>
    public partial class AddAttentionAndRestoreIndexes : Migration
    {
        private static readonly string[] IndexNames =
        [
            "IX_EcommerceOrders_StoreId_AttentionReason",
            "IX_EcommerceOrders_AttentionResolvedBy",
            "IX_StockMovements_EcommerceOrderId_ProductId_Reason",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql("SELECT pg_advisory_lock(7590001);", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_stat_progress_create_index p JOIN pg_class c ON c.oid = p.relid
                               WHERE c.relname IN ('EcommerceOrders', 'StockMovements') AND p.pid <> pg_backend_pid()) THEN
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on EcommerceOrders/StockMovements; retry the migration once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            foreach (var name in IndexNames)
            {
                migrationBuilder.Sql($"""DROP INDEX CONCURRENTLY IF EXISTS "{name}";""", suppressTransaction: true);
            }

            migrationBuilder.Sql(
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_StoreId_AttentionReason" ON "EcommerceOrders" ("StoreId", "AttentionReason") WHERE "AttentionReason" <> 0;""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_AttentionResolvedBy" ON "EcommerceOrders" ("AttentionResolvedBy");""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "IX_StockMovements_EcommerceOrderId_ProductId_Reason" ON "StockMovements" ("EcommerceOrderId", "ProductId", "Reason") WHERE "Reason" = 1;""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF (SELECT count(*) FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname IN ('IX_EcommerceOrders_StoreId_AttentionReason', 'IX_EcommerceOrders_AttentionResolvedBy', 'IX_StockMovements_EcommerceOrderId_ProductId_Reason')
                          AND i.indisvalid) <> 3 THEN
                        RAISE EXCEPTION '#759 indexes missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("SELECT pg_advisory_unlock(7590001);", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_StockMovements_EcommerceOrderId_ProductId_Reason";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_EcommerceOrders_AttentionResolvedBy";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_EcommerceOrders_StoreId_AttentionReason";""",
                suppressTransaction: true);
        }
    }
}
