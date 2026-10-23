using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #759 indexes, in their own migration so they can be built CONCURRENTLY (outside a
    /// transaction, suppressTransaction: true) without blocking writes to EcommerceOrders or
    /// StockMovements (ArggonStores Data). The model declares the same indexes, so the
    /// snapshot matches.
    /// If a concurrent build is interrupted PostgreSQL leaves an INVALID index behind;
    /// drop it (DROP INDEX CONCURRENTLY) and re-run the migration.
    /// </summary>
    public partial class AddAttentionAndRestoreIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Needs-attention filter (#758): only flagged orders are indexed.
            migrationBuilder.Sql(
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_StoreId_AttentionReason" ON "EcommerceOrders" ("StoreId", "AttentionReason") WHERE "AttentionReason" <> 0;""",
                suppressTransaction: true);

            // FK index for AttentionResolvedBy (ON DELETE SET NULL on Users).
            migrationBuilder.Sql(
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_AttentionResolvedBy" ON "EcommerceOrders" ("AttentionResolvedBy");""",
                suppressTransaction: true);

            // Backstop for the StockRestoredAt guard: one restore movement per order and
            // product (Reason 1 = StockMovementReason.OrderStockRestore).
            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "IX_StockMovements_EcommerceOrderId_ProductId_Reason" ON "StockMovements" ("EcommerceOrderId", "ProductId", "Reason") WHERE "Reason" = 1;""",
                suppressTransaction: true);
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
