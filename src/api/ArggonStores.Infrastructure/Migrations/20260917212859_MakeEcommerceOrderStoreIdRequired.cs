using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class MakeEcommerceOrderStoreIdRequired : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
















            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "EcommerceOrders" WHERE "StoreId" IS NULL) THEN
                        RAISE EXCEPTION 'MakeEcommerceOrderStoreIdRequired: found EcommerceOrders rows with NULL StoreId; orders are business records and were not deleted or backfilled — resolve them manually before migrating';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "EcommerceOrders",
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
                table: "EcommerceOrders",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
