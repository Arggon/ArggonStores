using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{





    public partial class AddOrderItemQuantityRestored : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<decimal>(
                name: "QuantityRestored",
                table: "EcommerceOrderItems",
                type: "numeric(18,3)",
                nullable: false,
                defaultValue: 0m);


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
