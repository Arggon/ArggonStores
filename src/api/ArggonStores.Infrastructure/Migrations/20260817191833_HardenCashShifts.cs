using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class HardenCashShifts : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "CashShifts",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_CashShifts_CashierId_StoreId",
                table: "CashShifts",
                columns: new[] { "CashierId", "StoreId" },
                unique: true,
                filter: "\"Status\" = 0");
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CashShifts_CashierId_StoreId",
                table: "CashShifts");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "CashShifts");
        }
    }
}
