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
                -- H1 (DBA review): the new columns have no statistics, so the planner
                -- estimates "OwnerType" = 2 at a handful of rows and picks a nested loop
                -- (hangs at 500k products). Refresh statistics FIRST, before any UPDATE.
                ANALYZE "Products";
                ANALYZE "StoreProducts";
                ANALYZE "Categories";

                WITH l AS MATERIALIZED (
                    SELECT "ProductId", MIN("StoreId"::text)::uuid AS "StoreId"
                    FROM "StoreProducts"
                    WHERE "IsActive"
                    GROUP BY "ProductId"
                    HAVING COUNT(DISTINCT "StoreId") = 1
                )
                UPDATE "Products" p
                SET "OwnerType" = 1, "OwnerStoreId" = l."StoreId"
                FROM l
                WHERE p."Id" = l."ProductId" AND p."OwnerType" = 2 AND p."OwnerStoreId" IS NULL;
                GET DIAGNOSTICS single_store = ROW_COUNT;

                SELECT COUNT(*) INTO multi_store FROM "Products" p
                WHERE p."OwnerType" = 2
                  AND (SELECT COUNT(DISTINCT sp."StoreId") FROM "StoreProducts" sp WHERE sp."ProductId" = p."Id" AND sp."IsActive") > 1;
                SELECT COUNT(*) INTO unlinked FROM "Products" p
                WHERE p."OwnerType" = 2
                  AND NOT EXISTS (SELECT 1 FROM "StoreProducts" sp WHERE sp."ProductId" = p."Id" AND sp."IsActive");

                -- Categories: aggregate active products once in a MATERIALIZED CTE (no
                -- per-category nested loop). Soft-deleted products (IsActive = false) are
                -- ignored (DBA L5): a category whose only other-store product is soft-deleted
                -- becomes owned by the store of its active products. Deleting it is still
                -- blocked by FK_Products_Categories (Restrict).
                CREATE TEMP TABLE catalog_729_cat_agg ON COMMIT DROP AS
                WITH agg AS MATERIALIZED (
                    SELECT "CategoryId",
                           COUNT(*) FILTER (WHERE "OwnerType" <> 1) AS non_store,
                           COUNT(DISTINCT "OwnerStoreId") AS owners,
                           MIN("OwnerStoreId"::text)::uuid AS "StoreId"
                    FROM "Products"
                    WHERE "IsActive"
                    GROUP BY "CategoryId"
                )
                SELECT * FROM agg;

                UPDATE "Categories" c
                SET "OwnerType" = 1, "OwnerStoreId" = o."StoreId"
                FROM catalog_729_cat_agg o
                WHERE c."Id" = o."CategoryId" AND o.non_store = 0 AND o.owners = 1
                  AND c."OwnerType" = 2 AND c."OwnerStoreId" IS NULL;
                GET DIAGNOSTICS cat_single = ROW_COUNT;

                -- L2: buckets come from the aggregate itself, not from "still Platform".
                SELECT COUNT(*) INTO cat_mixed FROM catalog_729_cat_agg o
                WHERE NOT (o.non_store = 0 AND o.owners = 1);
                SELECT COUNT(*) INTO cat_empty FROM "Categories" c
                WHERE NOT EXISTS (SELECT 1 FROM catalog_729_cat_agg o WHERE o."CategoryId" = c."Id");
                DROP TABLE catalog_729_cat_agg;

                RAISE NOTICE 'Issue #729 backfill (single-linker fallback, no creator data): products store-owned=%, platform multi-store=%, platform unlinked=%', single_store, multi_store, unlinked;
                RAISE NOTICE 'Issue #729 backfill: categories store-owned=%, platform mixed=%, platform empty=%', cat_single, cat_mixed, cat_empty;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // M1 (DBA review): this migration holds ACCESS EXCLUSIVE on Products and
            // Categories until commit (catalog read outage, ~10s at 500k products). Fail
            // fast instead of queueing behind a long transaction. See
            // docs/runbooks/catalog-ownership-migration.md (Command Timeout=0 required).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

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
                column: "OwnerStoreId",
                filter: "\"OwnerStoreId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_OwnerType_OwnerStoreId",
                table: "Products",
                sql: "(\"OwnerType\" = 1 AND \"OwnerStoreId\" IS NOT NULL) OR (\"OwnerType\" = 2 AND \"OwnerStoreId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_OwnerStoreId",
                table: "Categories",
                column: "OwnerStoreId",
                filter: "\"OwnerStoreId\" IS NOT NULL");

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
