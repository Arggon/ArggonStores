using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #782: build <c>UX_PaymentTransactions_Provider_ProviderPaymentId</c> CONCURRENTLY in
    /// its own migration so fresh environments (dev, e2e, rebuilt databases) converge without
    /// running the backfill-payment-ids job. The SQL is frozen as literals (same pattern as
    /// AddAttentionAndRestoreIndexes): editing PaymentIdIndexes later must not change what
    /// this already-applied migration means. PaymentIdIndexes mirrors it for the job and the
    /// health check.
    /// Prod gate: only apply after the prod payment-id backfill has run, <c>/health</c>
    /// reports <c>payment_indexes</c> Healthy, and Gonzalo signs off.
    /// Up order (Reviewer medium on #985): take session advisory lock 7590001 and the
    /// in-progress CREATE guard first, then the duplicate pre-check, then rename/drop INVALID
    /// leftovers and CREATE UNIQUE INDEX CONCURRENTLY. That serializes against the backfill
    /// job so a concurrent writer cannot insert a duplicate between the check and CREATE and
    /// leave an INVALID unique index. CONCURRENTLY cannot run inside a transaction, so each
    /// step uses suppressTransaction; unlock is best-effort at the end (and before a
    /// duplicate RAISE). If a mid-step throws, the session-scoped lock is released when the
    /// connection closes (#786 pattern).
    /// </summary>
    public partial class AddProviderPaymentIdUniqueIndex : Migration
    {
        private const string IndexName = "UX_PaymentTransactions_Provider_ProviderPaymentId";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #786 L11: 5s bounds the advisory lock, rename and drops; reset to 0 before CREATE.
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            // Session advisory lock shared with backfill-payment-ids (PaymentIdIndexes.AdvisoryLockKey).
            // Taken before the duplicate check so the check+CREATE window is serialized.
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
                    IF EXISTS (
                        SELECT 1
                        FROM pg_stat_progress_create_index p
                        JOIN pg_class c ON c.oid = p.relid
                        WHERE c.relname = 'PaymentTransactions' AND p.pid <> pg_backend_pid()
                    ) THEN
                        PERFORM pg_advisory_unlock(7590001);
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on PaymentTransactions; retry the migration once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            // Under the lock: fail before CREATE UNIQUE INDEX if duplicates would make it INVALID.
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
                        FROM "PaymentTransactions"
                        WHERE "ProviderPaymentId" IS NOT NULL
                        GROUP BY "Provider", "ProviderPaymentId"
                        HAVING count(*) > 1
                    ) d;

                    IF n > 0 THEN
                        SELECT string_agg(format('%s/%s [%s]', provider, payment_id, ids), '; ')
                        INTO sample
                        FROM (
                            SELECT "Provider" AS provider,
                                   "ProviderPaymentId" AS payment_id,
                                   string_agg("Id"::text, ', ' ORDER BY "Id") AS ids
                            FROM "PaymentTransactions"
                            WHERE "ProviderPaymentId" IS NOT NULL
                            GROUP BY "Provider", "ProviderPaymentId"
                            HAVING count(*) > 1
                            ORDER BY 1, 2
                            LIMIT 20
                        ) s;

                        PERFORM pg_advisory_unlock(7590001);
                        RAISE EXCEPTION
                            '#782: % duplicate (Provider, ProviderPaymentId) group(s) block "%". Resolve duplicates (backfill-payment-ids / Gonzalo OK) before this migration. Samples: %',
                            n, 'UX_PaymentTransactions_Provider_ProviderPaymentId', sample;
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            // Only INVALID leftovers are renamed + dropped; a valid copy is kept.
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'UX_PaymentTransactions_Provider_ProviderPaymentId'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv782');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "UX_PaymentTransactions_Provider_ProviderPaymentId_inv782";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "UX_PaymentTransactions_Provider_ProviderPaymentId" ON "PaymentTransactions" ("Provider", "ProviderPaymentId") WHERE "ProviderPaymentId" IS NOT NULL;""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'UX_PaymentTransactions_Provider_ProviderPaymentId'
                          AND i.indisvalid
                          AND i.indisunique
                    ) THEN
                        RAISE EXCEPTION '#782 index UX_PaymentTransactions_Provider_ProviderPaymentId missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            // Best-effort unlock (session release if a prior step threw and skipped this).
            migrationBuilder.Sql("SELECT pg_advisory_unlock(7590001);", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "UX_PaymentTransactions_Provider_ProviderPaymentId";""",
                suppressTransaction: true);
        }
    }
}
