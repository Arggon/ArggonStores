using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 / #1184 flag-on blocker 8 (Data MEDIUM from the #1180 re-gate): bound the
    /// <c>ListFailedForRetryAsync</c> inner DISTINCT ON scan with the 24h retry window and back the
    /// window predicate with a range index. <c>("MessageType","CreatedAt" DESC,"Id" DESC)</c> lets
    /// the planner range-seek only the window rows (the DISTINCT sort then runs over that small
    /// set); an expression index over the base idempotency key was prototyped but cannot range-bound
    /// <c>CreatedAt</c> and the planner did not choose it for MessageType-dominated tables.
    /// Built CONCURRENTLY outside the migration transaction per the prod-deploy strategy runbook
    /// (table can hold acuse history in environments where the sender flag was ever enabled); the
    /// migration fails closed if the index is missing/INVALID afterwards. Flags stay off.
    /// </summary>
    public partial class EmailSendRecordsRetryWindowIndex745 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);

            // Self-heal an INVALID leftover from an interrupted CONCURRENTLY build (repo #786/#1080
            // precedent): CREATE ... IF NOT EXISTS would skip it and the fail-closed guard below
            // would wedge every re-run until a manual DROP.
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

        /// <inheritdoc />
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
