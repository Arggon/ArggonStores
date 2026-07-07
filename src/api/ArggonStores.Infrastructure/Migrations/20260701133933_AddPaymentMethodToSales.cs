using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentMethodToSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EcommerceOrders_SourceCartId",
                table: "EcommerceOrders");

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "Sales",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EcommerceOrders_SourceCartId",
                table: "EcommerceOrders",
                column: "SourceCartId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EcommerceOrders_SourceCartId",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "Sales");

            migrationBuilder.CreateIndex(
                name: "IX_EcommerceOrders_SourceCartId",
                table: "EcommerceOrders",
                column: "SourceCartId");
        }
    }
}
