using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddSaleStoreCreatedAtIndex : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Sales_StoreId_CreatedAt",
                table: "Sales",
                columns: new[] { "StoreId", "CreatedAt" });
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_StoreId_CreatedAt",
                table: "Sales");
        }
    }
}
