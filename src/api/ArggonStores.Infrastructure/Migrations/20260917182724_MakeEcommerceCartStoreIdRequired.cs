using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class MakeEcommerceCartStoreIdRequired : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {








            migrationBuilder.Sql(
                """
                DELETE FROM "EcommerceCarts"
                WHERE "StoreId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "EcommerceCarts",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "EcommerceCarts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
