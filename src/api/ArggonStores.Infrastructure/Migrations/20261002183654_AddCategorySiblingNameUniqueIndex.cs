using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddCategorySiblingNameUniqueIndex : Migration
    {






        public const string IndexName = "IX_Categories_ParentCategoryId_SiblingName";


        protected override void Up(MigrationBuilder migrationBuilder)
        {



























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


            migrationBuilder.Sql($"""
                CREATE UNIQUE INDEX "{IndexName}"
                    ON "Categories" ("ParentCategoryId", lower("Name"))
                    NULLS NOT DISTINCT;
                """);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {



            migrationBuilder.Sql($"DROP INDEX IF EXISTS \"{IndexName}\";");
        }
    }
}
