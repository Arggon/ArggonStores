using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddEcommerceOrderPaymentMethod : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {






            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "EcommerceOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Card");
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "EcommerceOrders");
        }
    }
}
