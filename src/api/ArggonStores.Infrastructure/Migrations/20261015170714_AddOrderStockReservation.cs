using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddOrderStockReservation : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "StockReserved",
                table: "EcommerceOrders",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StockReserved",
                table: "EcommerceOrders");
        }
    }
}
