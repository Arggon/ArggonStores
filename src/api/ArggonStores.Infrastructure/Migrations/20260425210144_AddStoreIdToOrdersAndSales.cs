using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreIdToOrdersAndSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StoreId",
                table: "Sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StoreId",
                table: "EcommerceOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StoreId",
                table: "EcommerceCarts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sales_StoreId",
                table: "Sales",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_EcommerceOrders_StoreId",
                table: "EcommerceOrders",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_EcommerceCarts_StoreId",
                table: "EcommerceCarts",
                column: "StoreId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_StoreId",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_EcommerceOrders_StoreId",
                table: "EcommerceOrders");

            migrationBuilder.DropIndex(
                name: "IX_EcommerceCarts_StoreId",
                table: "EcommerceCarts");

            migrationBuilder.DropColumn(
                name: "StoreId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "StoreId",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "StoreId",
                table: "EcommerceCarts");
        }
    }
}
