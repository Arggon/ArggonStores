using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{







    public partial class AddStoreSubscriptionGraceKind : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "GraceKind",
                table: "StoreSubscriptions",
                type: "integer",
                nullable: true);


            migrationBuilder.Sql(
                """
                UPDATE "StoreSubscriptions"
                SET "GraceKind" = 0
                WHERE "GraceStartedAt" IS NOT NULL
                  AND "GraceStartedAt" = "TrialEndsAt"
                  AND "GraceKind" IS NULL;
                """);


            migrationBuilder.Sql(
                """
                UPDATE "StoreSubscriptions"
                SET "GraceKind" = 1
                WHERE "Status" IN (3, 4, 5)
                  AND "GraceStartedAt" IS NOT NULL
                  AND "GraceStartedAt" <> "TrialEndsAt"
                  AND "GraceKind" IS NULL;
                """);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "GraceKind",
                table: "StoreSubscriptions");
        }
    }
}
