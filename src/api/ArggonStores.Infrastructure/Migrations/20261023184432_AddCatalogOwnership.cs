using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogOwnership : Migration
    {
        /// <summary>
        /// Backfill for issue #729. There is no creator data (Product has no CreatedBy or
        /// creating-store column), so ownership falls back to the single-linker rule:
        /// a product actively linked by exactly one store becomes Store-owned by it
        /// (inactive StoreProducts links are not linkers, matching the edit check); every other
        /// product (multi-store or unlinked) stays Platform. It never picks "the first linker".
        /// A category becomes Store-owned only if all its active products are Store-owned by the
        /// same store (soft-deleted products are ignored); mixed and empty categories stay Platform. Only rows still at the default
        /// (Platform with no store) are touched, so the script is safe to re-run.
        /// Bucket counts are reported with RAISE NOTICE.
        /// </summary>
        public const string BackfillSql = """
            DO $$
            DECLARE
                single_store integer;
                multi_store integer;
                unlinked integer;
                cat_single integer;
                cat_mixed integer;
                cat_empty integer;
            BEGIN
                UPDATE "Products" p
                SET "OwnerType" = 1, "OwnerStoreId" = l."StoreId"
                FROM (
                    SELECT "ProductId", MIN("StoreId"::text)::uuid AS "StoreId"
                    FROM "StoreProducts"
                    WHERE "IsActive"
                    GROUP BY "ProductId"
                    HAVING COUNT(DISTINCT "StoreId") = 1
                ) l
                WHERE p."Id" = l."ProductId" AND p."OwnerType" = 2 AND p."OwnerStoreId" IS NULL;
                GET DIAGNOSTICS single_store = ROW_COUNT;

                SELECT COUNT(*) INTO multi_store FROM "Products" p
                WHERE p."OwnerType" = 2
                  AND (SELECT COUNT(DISTINCT sp."StoreId") FROM "StoreProducts" sp WHERE sp."ProductId" = p."Id" AND sp."IsActive") > 1;
                SELECT COUNT(*) INTO unlinked FROM "Products" p
                WHERE p."OwnerType" = 2
                  AND NOT EXISTS (SELECT 1 FROM "StoreProducts" sp WHERE sp."ProductId" = p."Id" AND sp."IsActive");

                UPDATE "Categories" c
                SET "OwnerType" = 1, "OwnerStoreId" = o."StoreId"
                FROM (
                    SELECT "CategoryId", MIN("OwnerStoreId"::text)::uuid AS "StoreId"
                    FROM "Products"
                    WHERE "CategoryId" IS NOT NULL AND "IsActive"
                    GROUP BY "CategoryId"
                    HAVING COUNT(*) FILTER (WHERE "OwnerType" <> 1) = 0
                       AND COUNT(DISTINCT "OwnerStoreId") = 1
                ) o
                WHERE c."Id" = o."CategoryId" AND c."OwnerType" = 2 AND c."OwnerStoreId" IS NULL;
                GET DIAGNOSTICS cat_single = ROW_COUNT;

                SELECT COUNT(*) INTO cat_empty FROM "Categories" c
                WHERE c."OwnerType" = 2
                  AND NOT EXISTS (SELECT 1 FROM "Products" p WHERE p."CategoryId" = c."Id" AND p."IsActive");
                SELECT COUNT(*) INTO cat_mixed FROM "Categories" c
                WHERE c."OwnerType" = 2
                  AND EXISTS (SELECT 1 FROM "Products" p WHERE p."CategoryId" = c."Id" AND p."IsActive");

                RAISE NOTICE 'Issue #729 backfill (single-linker fallback, no creator data): products store-owned=%, platform multi-store=%, platform unlinked=%', single_store, multi_store, unlinked;
                RAISE NOTICE 'Issue #729 backfill: categories store-owned=%, platform mixed=%, platform empty=%', cat_single, cat_mixed, cat_empty;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerStoreId",
                table: "Products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "OwnerType",
                table: "Products",
                type: "smallint",
                nullable: false,
                defaultValue: (short)2);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerStoreId",
                table: "Categories",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "OwnerType",
                table: "Categories",
                type: "smallint",
                nullable: false,
                defaultValue: (short)2);

            migrationBuilder.Sql(BackfillSql);

            migrationBuilder.CreateIndex(
                name: "IX_Products_OwnerStoreId",
                table: "Products",
                column: "OwnerStoreId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_OwnerType_OwnerStoreId",
                table: "Products",
                sql: "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_OwnerStoreId",
                table: "Categories",
                column: "OwnerStoreId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Categories_OwnerType_OwnerStoreId",
                table: "Categories",
                sql: "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_Categories_Stores_OwnerStoreId",
                table: "Categories",
                column: "OwnerStoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Stores_OwnerStoreId",
                table: "Products",
                column: "OwnerStoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Categories_Stores_OwnerStoreId",
                table: "Categories");

            migrationBuilder.DropForeignKey(
                name: "FK_Products_Stores_OwnerStoreId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_OwnerStoreId",
                table: "Products");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_OwnerType_OwnerStoreId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Categories_OwnerStoreId",
                table: "Categories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Categories_OwnerType_OwnerStoreId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "OwnerStoreId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "OwnerType",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "OwnerStoreId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "OwnerType",
                table: "Categories");
        }
    }
}
