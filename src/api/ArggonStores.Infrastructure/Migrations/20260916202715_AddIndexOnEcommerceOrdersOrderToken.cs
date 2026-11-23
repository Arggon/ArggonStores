using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddIndexOnEcommerceOrdersOrderToken : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_EcommerceOrders_OrderToken",
                table: "EcommerceOrders",
                column: "OrderToken",
                unique: true);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EcommerceOrders_OrderToken",
                table: "EcommerceOrders");
        }
    }
}
