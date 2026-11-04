using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 constancia retention/purge (task-745-b2-constancia-retention-purge):
    /// expand RetainUntil / LegalHold / DecidedAt / EffectiveAt / SentAt on SubscriptionConstancias.
    /// Batched backfill; CHECK NOT VALID; column UPDATE grants (RetainUntil, LegalHold, SentAt);
    /// BEFORE UPDATE freeze (identity + ContentBody + monotonic RetainUntil + set-once SentAt/DecidedAt/EffectiveAt);
    /// CONCURRENTLY indexes. VALIDATE + SET NOT NULL in this migration after backfill.
    /// Timestamps after open #1170 (20261104130000–130300). lock_timeout 5s; reversible Down.
    /// </summary>
    public partial class AddSubscriptionConstanciaRetention745B2 : Migration
    {
        private const int BackfillBatchSize = 5000;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Expand: nullable first (except LegalHold default false — PG 11+ fast ADD).
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    ADD COLUMN IF NOT EXISTS "DecidedAt" timestamp with time zone NULL,
                    ADD COLUMN IF NOT EXISTS "EffectiveAt" timestamp with time zone NULL,
                    ADD COLUMN IF NOT EXISTS "SentAt" timestamp with time zone NULL,
                    ADD COLUMN IF NOT EXISTS "RetainUntil" date NULL,
                    ADD COLUMN IF NOT EXISTS "LegalHold" boolean NOT NULL DEFAULT FALSE;
                """);

            // Commit-per-batch backfill outside the migration transaction.
            migrationBuilder.Sql(
                $$"""
                CREATE OR REPLACE PROCEDURE public.backfill_subscription_constancia_retention_745b2()
                LANGUAGE plpgsql
                AS $proc$
                DECLARE
                    updated integer;
                BEGIN
                    LOOP
                        UPDATE public."SubscriptionConstancias" c
                        SET
                            "DecidedAt" = COALESCE(c."DecidedAt", c."RequestedAt"),
                            "EffectiveAt" = COALESCE(c."EffectiveAt", c."RequestedAt"),
                            "RetainUntil" = COALESCE(
                                c."RetainUntil",
                                ((c."CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date
                                    + INTERVAL '5 years')::date)
                        WHERE c.ctid = ANY (
                            ARRAY(
                                SELECT c2.ctid
                                FROM public."SubscriptionConstancias" c2
                                WHERE c2."DecidedAt" IS NULL
                                   OR c2."EffectiveAt" IS NULL
                                   OR c2."RetainUntil" IS NULL
                                LIMIT {{BackfillBatchSize}}
                            )
                        );
                        GET DIAGNOSTICS updated = ROW_COUNT;
                        COMMIT;
                        EXIT WHEN updated = 0;
                    END LOOP;
                END;
                $proc$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                "CALL public.backfill_subscription_constancia_retention_745b2();",
                suppressTransaction: true);
            migrationBuilder.Sql(
                "DROP PROCEDURE IF EXISTS public.backfill_subscription_constancia_retention_745b2();",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    null_n bigint;
                BEGIN
                    SELECT count(*) INTO null_n
                    FROM public."SubscriptionConstancias"
                    WHERE "DecidedAt" IS NULL OR "EffectiveAt" IS NULL OR "RetainUntil" IS NULL;
                    IF null_n > 0 THEN
                        RAISE EXCEPTION '#745 B2 retention backfill left % null DecidedAt/EffectiveAt/RetainUntil rows', null_n;
                    END IF;
                END $$;
                """);

            // #827: NOT VALID now; VALIDATE in companion migration.
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt"
                    CHECK (
                        "RetainUntil" >= (("CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date)
                    ) NOT VALID;
                """);

            // Narrow UPDATE: only retention/hold/delivery columns. Identity + ContentBody stay frozen at GRANT level.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        GRANT UPDATE ("RetainUntil", "LegalHold", "SentAt")
                            ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        -- Keep SELECT, INSERT; still no DELETE/TRUNCATE/REFERENCES/TRIGGER.
                        REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                    END IF;
                END $$;
                """);

            // Freeze trigger: identity/ContentBody immutable; RetainUntil monotonic;
            // DecidedAt/EffectiveAt/SentAt set-once (NULL→value only).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_freeze()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $fn$
                BEGIN
                    IF NEW."Id" IS DISTINCT FROM OLD."Id"
                       OR NEW."StoreId" IS DISTINCT FROM OLD."StoreId"
                       OR NEW."StoreSubscriptionId" IS DISTINCT FROM OLD."StoreSubscriptionId"
                       OR NEW."CancellationRequestId" IS DISTINCT FROM OLD."CancellationRequestId"
                       OR NEW."Kind" IS DISTINCT FROM OLD."Kind"
                       OR NEW."TramiteId" IS DISTINCT FROM OLD."TramiteId"
                       OR NEW."RequestedAt" IS DISTINCT FROM OLD."RequestedAt"
                       OR NEW."DueByAt" IS DISTINCT FROM OLD."DueByAt"
                       OR NEW."Channel" IS DISTINCT FROM OLD."Channel"
                       OR NEW."DeliveryStatus" IS DISTINCT FROM OLD."DeliveryStatus"
                       OR NEW."ContentBody" IS DISTINCT FROM OLD."ContentBody"
                       OR NEW."TemplateKey" IS DISTINCT FROM OLD."TemplateKey"
                       OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                    THEN
                        RAISE EXCEPTION 'SubscriptionConstancias identity/content columns are immutable.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF NEW."RetainUntil" < OLD."RetainUntil" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.RetainUntil may only move later.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF OLD."DecidedAt" IS NOT NULL AND NEW."DecidedAt" IS DISTINCT FROM OLD."DecidedAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.DecidedAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;
                    IF OLD."EffectiveAt" IS NOT NULL AND NEW."EffectiveAt" IS DISTINCT FROM OLD."EffectiveAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.EffectiveAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;
                    IF OLD."SentAt" IS NOT NULL AND NEW."SentAt" IS DISTINCT FROM OLD."SentAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.SentAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_freeze
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_freeze
                    BEFORE UPDATE ON public."SubscriptionConstancias"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.subscription_constancia_retention_freeze();
                """);

            // Indexes CONCURRENTLY on existing table (H1).
            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_SubscriptionConstancias_StoreId_RetainUntil"
                    ON public."SubscriptionConstancias" ("StoreId", "RetainUntil");
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_SubscriptionConstancias_LegalHold"
                    ON public."SubscriptionConstancias" ("LegalHold")
                    WHERE "LegalHold" = TRUE;
                """,
                suppressTransaction: true);
            // Composite StoreId+RetainUntil supersedes StoreId-only.
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_SubscriptionConstancias_StoreId";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

            // #827: VALIDATE then SET NOT NULL (after backfill + NOT VALID).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt";
                """);
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    ALTER COLUMN "DecidedAt" SET NOT NULL,
                    ALTER COLUMN "EffectiveAt" SET NOT NULL,
                    ALTER COLUMN "RetainUntil" SET NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_freeze
                    ON public."SubscriptionConstancias";
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_freeze();
                """,
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_SubscriptionConstancias_LegalHold";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_SubscriptionConstancias_StoreId_RetainUntil";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_SubscriptionConstancias_StoreId"
                    ON public."SubscriptionConstancias" ("StoreId");
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt";
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        -- Restore append-only posture from #1175.
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP COLUMN IF EXISTS "DecidedAt",
                    DROP COLUMN IF EXISTS "EffectiveAt",
                    DROP COLUMN IF EXISTS "SentAt",
                    DROP COLUMN IF EXISTS "RetainUntil",
                    DROP COLUMN IF EXISTS "LegalHold";
                """);
        }
    }
}
