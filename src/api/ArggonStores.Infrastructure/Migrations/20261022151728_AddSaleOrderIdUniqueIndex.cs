using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddSaleOrderIdUniqueIndex : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                table: "Sales",
                type: "uuid",
                nullable: true);



            migrationBuilder.Sql(
                "UPDATE \"Sales\" s SET \"OrderId\" = s.\"ExternalId\" " +
                "WHERE s.\"Source\" = 'Ecommerce' " +
                "AND EXISTS (SELECT 1 FROM \"EcommerceOrders\" o WHERE o.\"Id\" = s.\"ExternalId\");");

            migrationBuilder.CreateIndex(
                name: "IX_Sales_OrderId",
                table: "Sales",
                column: "OrderId",
                unique: true,
                filter: "\"OrderId\" IS NOT NULL");
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_OrderId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "Sales");
        }
    }
}
