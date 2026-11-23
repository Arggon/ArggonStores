using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{







    public partial class AddUniqueMercadoPagoUserIdIndex : Migration
    {
        private const string IndexName = "UX_StoreSettings_MercadoPagoUserId";


        protected override void Up(MigrationBuilder migrationBuilder)
        {


            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_stat_progress_create_index p
                        JOIN pg_class c ON c.oid = p.relid
                        WHERE c.relname = 'StoreSettings' AND p.pid <> pg_backend_pid()
                    ) THEN
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on StoreSettings; retry the migration once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);



            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    n bigint;
                    sample text;
                BEGIN
                    SELECT count(*) INTO n
                    FROM (
                        SELECT 1
                        FROM "StoreSettings"
                        WHERE "MercadoPagoUserId" IS NOT NULL
                        GROUP BY "MercadoPagoUserId"
                        HAVING count(*) > 1
                    ) d;

                    IF n > 0 THEN
                        SELECT string_agg(format('%s [%s]', mp_user_id, store_ids), '; ')
                        INTO sample
                        FROM (
                            SELECT "MercadoPagoUserId" AS mp_user_id,
                                   string_agg("StoreId"::text, ', ' ORDER BY "StoreId") AS store_ids
                            FROM "StoreSettings"
                            WHERE "MercadoPagoUserId" IS NOT NULL
                            GROUP BY "MercadoPagoUserId"
                            HAVING count(*) > 1
                            ORDER BY 1
                            LIMIT 20
                        ) s;

                        RAISE EXCEPTION
                            '#1054: % duplicate MercadoPagoUserId group(s) block "%". Resolve duplicates (never auto-delete) before this migration. Samples: %',
                            n, 'UX_StoreSettings_MercadoPagoUserId', sample;
                    END IF;
                END $$;
                """,
                suppressTransaction: true);


            migrationBuilder.Sql(
                """
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'UX_StoreSettings_MercadoPagoUserId'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv1054');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "UX_StoreSettings_MercadoPagoUserId_inv1054";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "UX_StoreSettings_MercadoPagoUserId"
                ON "StoreSettings" ("MercadoPagoUserId")
                WHERE "MercadoPagoUserId" IS NOT NULL;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'UX_StoreSettings_MercadoPagoUserId'
                          AND i.indisvalid
                          AND i.indisunique
                    ) THEN
                        RAISE EXCEPTION '#1054 index UX_StoreSettings_MercadoPagoUserId missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{IndexName}";""",
                suppressTransaction: true);
        }
    }
}
