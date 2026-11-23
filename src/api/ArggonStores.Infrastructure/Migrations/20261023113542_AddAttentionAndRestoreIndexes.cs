using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{














    public partial class AddAttentionAndRestoreIndexes : Migration
    {
        private static readonly string[] IndexNames =
        [
            "IX_EcommerceOrders_StoreId_AttentionReason",
            "IX_EcommerceOrders_AttentionResolvedBy",
            "IX_StockMovements_EcommerceOrderId_ProductId_Reason",
        ];


        protected override void Up(MigrationBuilder migrationBuilder)
        {



            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);




            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT pg_try_advisory_lock(7590001) THEN
                        RAISE EXCEPTION 'Advisory lock 7590001 is held (backfill-payment-ids job or another migration run); retry once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_stat_progress_create_index p JOIN pg_class c ON c.oid = p.relid
                               WHERE c.relname IN ('EcommerceOrders', 'StockMovements') AND p.pid <> pg_backend_pid()) THEN
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on EcommerceOrders/StockMovements; retry the migration once it finishes';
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
                             WHERE c.relname IN ('IX_EcommerceOrders_StoreId_AttentionReason', 'IX_EcommerceOrders_AttentionResolvedBy', 'IX_StockMovements_EcommerceOrderId_ProductId_Reason')
                               AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv786');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);
            foreach (var name in IndexNames)
            {
                migrationBuilder.Sql($"""DROP INDEX CONCURRENTLY IF EXISTS "{name}_inv786";""", suppressTransaction: true);
            }

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_StoreId_AttentionReason" ON "EcommerceOrders" ("StoreId", "AttentionReason") WHERE "AttentionReason" <> 0;""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EcommerceOrders_AttentionResolvedBy" ON "EcommerceOrders" ("AttentionResolvedBy");""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "IX_StockMovements_EcommerceOrderId_ProductId_Reason" ON "StockMovements" ("EcommerceOrderId", "ProductId", "Reason") WHERE "Reason" = 1;""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF (SELECT count(*) FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname IN ('IX_EcommerceOrders_StoreId_AttentionReason', 'IX_EcommerceOrders_AttentionResolvedBy', 'IX_StockMovements_EcommerceOrderId_ProductId_Reason')
                          AND i.indisvalid) <> 3 THEN
                        RAISE EXCEPTION '#759 indexes missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("SELECT pg_advisory_unlock(7590001);", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_StockMovements_EcommerceOrderId_ProductId_Reason";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_EcommerceOrders_AttentionResolvedBy";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_EcommerceOrders_StoreId_AttentionReason";""",
                suppressTransaction: true);
        }
    }
}
