using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{





    public partial class AddPendingCardReconcileIndex : Migration
    {
        private const string IndexName = "IX_EcommerceOrders_StoreId_CreatedAt_PendingCard";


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
                        WHERE c.relname = 'EcommerceOrders' AND p.pid <> pg_backend_pid()
                    ) THEN
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on EcommerceOrders; retry the migration once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);


            migrationBuilder.Sql(
                """
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN SELECT c.relname FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                             WHERE c.relname = 'IX_EcommerceOrders_StoreId_CreatedAt_PendingCard'
                               AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv748');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_EcommerceOrders_StoreId_CreatedAt_PendingCard_inv748";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_StoreId_CreatedAt_PendingCard"
                ON "EcommerceOrders" ("StoreId", "CreatedAt")
                WHERE "Status" = 1 AND "PaymentMethod" = 'Card';
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF (SELECT count(*) FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'IX_EcommerceOrders_StoreId_CreatedAt_PendingCard'
                          AND i.indisvalid) <> 1 THEN
                        RAISE EXCEPTION '#748 index IX_EcommerceOrders_StoreId_CreatedAt_PendingCard missing or INVALID after CREATE INDEX CONCURRENTLY';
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
