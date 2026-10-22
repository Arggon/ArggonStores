using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleOrderIdAndOrderConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                table: "Sales",
                type: "uuid",
                nullable: true);

            // Backfill: order-converted sales already carry the order id as ExternalId
            // (unique), so this cannot create duplicates for the new unique index.
            migrationBuilder.Sql(
                "UPDATE \"Sales\" s SET \"OrderId\" = s.\"ExternalId\" " +
                "WHERE s.\"Source\" = 'Ecommerce' " +
                "AND EXISTS (SELECT 1 FROM \"EcommerceOrders\" o WHERE o.\"Id\" = s.\"ExternalId\");");

            // xmin is a PostgreSQL system column: Npgsql emits no DDL for it (same as
            // AddCartXminConcurrencyToken); this only records the concurrency token.
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "EcommerceOrders",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_Sales_OrderId",
                table: "Sales",
                column: "OrderId",
                unique: true,
                filter: "\"OrderId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_OrderId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "EcommerceOrders");
        }
    }
}
