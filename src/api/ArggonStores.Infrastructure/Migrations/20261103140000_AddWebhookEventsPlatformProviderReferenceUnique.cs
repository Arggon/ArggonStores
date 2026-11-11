using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 PD2 / Data: partial unique
    /// <c>UQ_WebhookEvents_Provider_ProviderReference_PlatformNullStore</c>
    /// on (<c>Provider</c>, <c>ProviderReference</c>) WHERE <c>StoreId</c> IS NULL.
    /// Built <c>CONCURRENTLY</c> (non-transactional) with lock_timeout 5s, read-only
    /// duplicate pre-check (no automatic deletes), INVALID leftover rename+drop, and
    /// post-create validity assert. Does not change the existing
    /// (Provider, StoreId, ProviderReference) unique. Reversible Down via
    /// <c>DROP INDEX CONCURRENTLY</c>.
    /// </summary>
    public partial class AddWebhookEventsPlatformProviderReferenceUnique : Migration
    {
        private const string IndexName = "UQ_WebhookEvents_Provider_ProviderReference_PlatformNullStore";
        private const long AdvisoryLockKey = 7590973;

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
                        WHERE c.relname = 'WebhookEvents' AND p.pid <> pg_backend_pid()
                    ) THEN
                        PERFORM pg_advisory_unlock(7590973);
                        RAISE EXCEPTION 'Another CREATE INDEX is in progress on WebhookEvents; retry once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            // Read-only duplicate pre-check — fail with a clear message; never auto-delete.
            migrationBuilder.Sql(
                $"""
                DO $$
                DECLARE
                    n bigint;
                    sample text;
                BEGIN
                    SELECT count(*) INTO n
                    FROM (
                        SELECT 1
                        FROM "WebhookEvents"
                        WHERE "StoreId" IS NULL
                        GROUP BY "Provider", "ProviderReference"
                        HAVING count(*) > 1
                    ) d;

                    IF n > 0 THEN
                        SELECT string_agg(format('%s/%s [%s]', provider, reference, ids), '; ')
                        INTO sample
                        FROM (
                            SELECT "Provider" AS provider,
                                   "ProviderReference" AS reference,
                                   string_agg("Id"::text, ', ' ORDER BY "Id") AS ids
                            FROM "WebhookEvents"
                            WHERE "StoreId" IS NULL
                            GROUP BY "Provider", "ProviderReference"
                            HAVING count(*) > 1
                            ORDER BY 1, 2
                            LIMIT 20
                        ) s;

                        PERFORM pg_advisory_unlock(7590973);
                        RAISE EXCEPTION
                            '#973 PD2: % duplicate (Provider, ProviderReference) group(s) with StoreId IS NULL block "%". Resolve duplicates before this migration (no automatic deletes). Samples: %',
                            n, '{IndexName}', sample;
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
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv973');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{IndexName}_inv973";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""
                CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "{IndexName}"
                  ON "WebhookEvents" ("Provider", "ProviderReference")
                  WHERE "StoreId" IS NULL;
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
                        PERFORM pg_advisory_unlock(7590973);
                        RAISE EXCEPTION '#973 PD2 index {IndexName} missing or INVALID after CREATE UNIQUE INDEX CONCURRENTLY';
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
