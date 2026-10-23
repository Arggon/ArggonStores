using ArggonStores.Infrastructure.Data.Maintenance;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #759 indexes, in their own migration so they are built CONCURRENTLY (outside a
    /// transaction) without blocking writes (ArggonStores Data). Definitions live in
    /// <see cref="PaymentIdIndexes"/>; the model declares the same indexes so the snapshot
    /// matches.
    /// Security P2-1 / Data L1: an interrupted CONCURRENTLY build leaves an INVALID index
    /// that IF NOT EXISTS would silently skip. Each index is therefore: INVALID copy
    /// dropped, built, then asserted valid (the migration fails loudly otherwise, so it is
    /// not recorded as applied). For prod, run `backfill-payment-ids` (which builds and
    /// verifies the same indexes) before the deploy so startup auto-migrate (#734) only
    /// finds valid indexes and returns immediately. See docs/runbooks/backfill-payment-ids.md.
    /// </summary>
    public partial class AddAttentionAndRestoreIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var index in PaymentIdIndexes.MigrationIndexes)
            {
                migrationBuilder.Sql(index.DropIfInvalidSql, suppressTransaction: true);
                migrationBuilder.Sql(index.CreateSql, suppressTransaction: true);
                migrationBuilder.Sql(index.AssertValidSql, suppressTransaction: true);
            }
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
