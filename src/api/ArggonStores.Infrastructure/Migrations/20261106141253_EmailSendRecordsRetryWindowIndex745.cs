using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{











    public partial class EmailSendRecordsRetryWindowIndex745 : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);




            migrationBuilder.Sql(
                """
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'IX_EmailSendRecords_RetryWindow'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv745');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_EmailSendRecords_RetryWindow_inv745";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_EmailSendRecords_RetryWindow"
                    ON public."EmailSendRecords" ("MessageType", "CreatedAt" DESC, "Id" DESC);
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'IX_EmailSendRecords_RetryWindow' AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#745 retry-window index missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_EmailSendRecords_RetryWindow";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_EmailSendRecords_RetryWindow_inv745";""",
                suppressTransaction: true);
        }
    }
}
