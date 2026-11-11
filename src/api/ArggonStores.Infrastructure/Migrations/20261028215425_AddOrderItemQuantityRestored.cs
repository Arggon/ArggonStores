using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #749: per-line QuantityRestored ledger for PartialRefund merchant picks and for
    /// remaining-qty full restores. Backfills lines on orders that already claimed
    /// StockRestoredAt so the ledger matches inventory. Reversible Down.
    /// </summary>
    public partial class AddOrderItemQuantityRestored : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<decimal>(
                name: "QuantityRestored",
                table: "EcommerceOrderItems",
                type: "numeric(18,3)",
                nullable: false,
                defaultValue: 0m);

            // Orders that already restored stock (#823) must show as fully restored in the ledger.
            migrationBuilder.Sql(
                """
                UPDATE "EcommerceOrderItems" AS i
                SET "QuantityRestored" = i."Quantity"
                FROM "EcommerceOrders" AS o
                WHERE i."EcommerceOrderId" = o."Id"
                  AND o."StockRestoredAt" IS NOT NULL;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_EcommerceOrderItems_QuantityRestored",
                table: "EcommerceOrderItems",
                sql: "\"QuantityRestored\" >= 0 AND \"QuantityRestored\" <= \"Quantity\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_EcommerceOrderItems_QuantityRestored",
                table: "EcommerceOrderItems");

            migrationBuilder.DropColumn(
                name: "QuantityRestored",
                table: "EcommerceOrderItems");
        }
    }
}
