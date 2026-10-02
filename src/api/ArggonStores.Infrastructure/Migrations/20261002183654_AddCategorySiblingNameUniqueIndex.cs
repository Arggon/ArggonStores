using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCategorySiblingNameUniqueIndex : Migration
    {
        /// <summary>
        /// Name of the unique index backing the category sibling-name rule. It appears
        /// as <c>ConstraintName</c> on the 23505 unique-violation the rule's race loser
        /// receives, so keep it stable: <c>CategoryService</c> translates that violation
        /// into the friendly duplicate-name 409.
        /// </summary>
        public const string IndexName = "IX_Categories_ParentCategoryId_SiblingName";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The DB-level backstop for spec category-manager-142: a category name is
            // unique among its siblings (same ParentCategoryId, root categories being
            // siblings of each other), compared case-insensitively. NOT a global unique
            // index on Name — the same name under a different parent is a distinct node
            // and must stay accepted. The key mirrors CategoryRepository's sibling check
            // exactly: (ParentCategoryId, lower("Name")) — names are stored trimmed, so
            // no btrim in the key.
            //
            // EF Core's model cannot express an expression index, so this index is
            // created here by hand (the model snapshot intentionally has no matching
            // entry; see the Category section in PosDbContext). NULLS NOT DISTINCT makes
            // root rows (ParentCategoryId NULL, which SQL unique indexes treat as
            // distinct by default) behave as one sibling group; requires PostgreSQL 15+
            // (dev/test run postgres:16, Azure Flexible Server provisions ≥ 15).

            // 1) Pre-existing duplicates must be gone before the index can be created.
            //    The contract says a duplicate sibling name is a refused write, not a
            //    distinct node — two identical siblings are indistinguishable to every
            //    downstream surface, so suffixing them (creating nodes the contract says
            //    do not exist) or failing startup (bricking auto-migrate over a state
            //    the app itself refuses to produce) would both be wrong. Instead each
            //    duplicate group merges into its keeper: the sibling with the lowest Id
            //    (deterministic for a given database, independent of when the migration
            //    runs); the losers' products and child categories move to the keeper and
            //    the losers are deleted. Merging can surface a new duplicate group one
            //    level down (e.g. "Milk" under two "Dairy" roots), so the merge loops
            //    until a pass merges nothing.
            migrationBuilder.Sql($"""
                DO $$
                DECLARE
                    merged integer := 1;
                BEGIN
                    WHILE merged > 0 LOOP
                        WITH groups AS (
                            SELECT "ParentCategoryId"                          AS parent_id,
                                   lower("Name")                               AS name_key,
                                   (array_agg("Id" ORDER BY "Id"))[1]          AS keeper_id
                            FROM "Categories"
                            GROUP BY "ParentCategoryId", lower("Name")
                            HAVING count(*) > 1
                        ), victims AS (
                            SELECT c."Id" AS victim_id, g.keeper_id
                            FROM "Categories" c
                            JOIN groups g
                              ON c."ParentCategoryId" IS NOT DISTINCT FROM g.parent_id
                             AND lower(c."Name") = g.name_key
                             AND c."Id" <> g.keeper_id
                        ), move_products AS (
                            UPDATE "Products" p
                            SET "CategoryId" = v.keeper_id
                            FROM victims v
                            WHERE p."CategoryId" = v.victim_id
                        ), move_children AS (
                            UPDATE "Categories" ch
                            SET "ParentCategoryId" = v.keeper_id
                            FROM victims v
                            WHERE ch."ParentCategoryId" = v.victim_id
                        )
                        DELETE FROM "Categories" c
                        USING victims v
                        WHERE c."Id" = v.victim_id;
                        GET DIAGNOSTICS merged = ROW_COUNT;
                    END LOOP;
                END $$;
                """);

            // 2) The backstop itself: exactly one sibling may hold a given lowercased name.
            migrationBuilder.Sql($"""
                CREATE UNIQUE INDEX "{IndexName}"
                    ON "Categories" ("ParentCategoryId", lower("Name"))
                    NULLS NOT DISTINCT;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The merged duplicates are not resurrected: the merge preserved every
            // product and child relationship, so re-creating the losers would only
            // re-introduce rows the contract refuses.
            migrationBuilder.Sql($"DROP INDEX IF EXISTS \"{IndexName}\";");
        }
    }
}
