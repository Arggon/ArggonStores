using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogOwnerStoreId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerStoreId",
                table: "Products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerStoreId",
                table: "Categories",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_OwnerStoreId",
                table: "Products",
                column: "OwnerStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_OwnerStoreId",
                table: "Categories",
                column: "OwnerStoreId");

            // Issue #729 backfill: a legacy product linked to exactly one store is
            // owned by that store. Products shared by several stores (or by none)
            // stay unowned, which makes them read-only for every tenant.
            migrationBuilder.Sql("""
                UPDATE "Products" p
                SET "OwnerStoreId" = links."StoreId"
                FROM (
                    SELECT "ProductId", MIN("StoreId"::text)::uuid AS "StoreId"
                    FROM "StoreProducts"
                    GROUP BY "ProductId"
                    HAVING COUNT(DISTINCT "StoreId") = 1
                ) links
                WHERE p."Id" = links."ProductId" AND p."OwnerStoreId" IS NULL;
                """);

            // A legacy category whose products all belong to a single store is owned
            // by that store; categories used by several stores stay unowned.
            migrationBuilder.Sql("""
                UPDATE "Categories" c
                SET "OwnerStoreId" = usage."StoreId"
                FROM (
                    SELECT p."CategoryId", MIN(sp."StoreId"::text)::uuid AS "StoreId"
                    FROM "Products" p
                    JOIN "StoreProducts" sp ON sp."ProductId" = p."Id"
                    GROUP BY p."CategoryId"
                    HAVING COUNT(DISTINCT sp."StoreId") = 1
                ) usage
                WHERE c."Id" = usage."CategoryId" AND c."OwnerStoreId" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_OwnerStoreId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Categories_OwnerStoreId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "OwnerStoreId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "OwnerStoreId",
                table: "Categories");
        }
    }
}
