using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 Slice 4 / Data: expand-only partial index
    /// <c>IX_StoreSubscriptions_LifecycleSweep</c> on (<c>Status</c>, <c>TrialEndsAt</c>)
    /// WHERE Status IN (Trial, Awaiting, PastDue, ReadOnly, Suspended), built
    /// <c>CONCURRENTLY</c> (non-transactional) with lock_timeout 5s / 0 for CREATE,
    /// INVALID leftover rename+drop, and post-create validity assert. Reversible Down
    /// via <c>DROP INDEX CONCURRENTLY</c>. Snapshot/model already declare the index;
    /// this Up must not use transactional <c>CreateIndex</c>.
    /// </summary>
    public partial class AddStoreSubscriptionsLifecycleSweepIndex : Migration
    {
        private const string IndexName = "IX_StoreSubscriptions_LifecycleSweep";
        private const long AdvisoryLockKey = 7591080;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT pg_try_advisory_lock({AdvisoryLockKey}) THEN
                        RAISE EXCEPTION 'Advisory lock {AdvisoryLockKey} is held; retry once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_stat_progress_create_index p
                        JOIN pg_class c ON c.oid = p.relid
                        WHERE c.relname = 'StoreSubscriptions' AND p.pid <> pg_backend_pid()
                    ) THEN
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on StoreSubscriptions; retry once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{IndexName}'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv1080');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{IndexName}_inv1080";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "{IndexName}"
                  ON "StoreSubscriptions" ("Status", "TrialEndsAt")
                  WHERE "Status" IN (0, 2, 3, 4, 5);
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{IndexName}'
                          AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#973 index {IndexName} missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql($"SELECT pg_advisory_unlock({AdvisoryLockKey});", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{IndexName}";""",
                suppressTransaction: true);
        }
    }
}
