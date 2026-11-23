using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{



















    public partial class DropRedundantInvoiceAttemptsInvoiceIdIndex1188 : Migration
    {
        private const string Composite = "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId_StoreId";
        private const string Single = "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId";


        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            DropInvalidLeftover(migrationBuilder, Composite, "PlatSubInvAtt_InvoiceId_StoreId_inv1188");
            migrationBuilder.Sql(
                $"""
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "{Composite}"
                    ON public."PlatformSubscriptionInvoiceAttempts" ("InvoiceId", "StoreId");
                """,
                suppressTransaction: true);
            RequireValid(migrationBuilder, Composite);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS public."{Single}";""",
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            DropInvalidLeftover(migrationBuilder, Single, "PlatSubInvAtt_InvoiceId_inv1188");
            migrationBuilder.Sql(
                $"""
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "{Single}"
                    ON public."PlatformSubscriptionInvoiceAttempts" ("InvoiceId");
                """,
                suppressTransaction: true);
            RequireValid(migrationBuilder, Single);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS public."{Composite}";""",
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }



        private static void DropInvalidLeftover(MigrationBuilder migrationBuilder, string index, string parkedName)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public'
                          AND c.relname = '{index}'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX public.%I RENAME TO %I', r.relname, '{parkedName}');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS public."{parkedName}";""",
                suppressTransaction: true);
        }

        private static void RequireValid(MigrationBuilder migrationBuilder, string index)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public' AND c.relname = '{index}' AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#1188 index % missing or INVALID after CREATE INDEX CONCURRENTLY', '{index}';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
        }
    }
}
