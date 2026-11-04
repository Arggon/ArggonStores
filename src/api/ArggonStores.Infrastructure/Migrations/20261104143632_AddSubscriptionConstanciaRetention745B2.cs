using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 constancia retention/purge (task-745-b2-constancia-retention-purge):
    /// expand RetainUntil / LegalHold / DecidedAt / EffectiveAt on SubscriptionConstancias.
    /// Batched backfill (DecidedAt/EffectiveAt ≈ RequestedAt — documented approximation);
    /// CHECK RetainUntil &gt;= ART(CreatedAt)+5y NOT VALID→VALIDATE; IS NOT NULL via #827 recipe
    /// (temp INSERT fill trigger + CHECK NOT VALID→VALIDATE→SET NOT NULL);
    /// column UPDATE grants (RetainUntil, LegalHold only — SentAt dropped; delivery → #1180);
    /// BEFORE UPDATE freeze (identity + ContentBody + monotonic RetainUntil + set-once DecidedAt/EffectiveAt
    /// + LegalHold clear blocked unless DEFINER GUC); BEFORE DELETE (RetainUntil &lt;= today AND NOT LegalHold);
    /// BEFORE TRUNCATE always raises; append-only SubscriptionConstanciaRetentionEvents audit
    /// (set hold / extend RetainUntil via trigger; clear via DEFINER release);
    /// DEFINER subscription_constancia_release_legal_hold (pinned search_path, REVOKE from PUBLIC+arggon_app);
    /// CONCURRENTLY indexes. lock_timeout 5s on every transactional step; reversible Down.
    /// Long-retention purge path deferred to a follow-up. Timestamps after open #1170 (130000–130300).
    /// </summary>
    public partial class AddSubscriptionConstanciaRetention745B2 : Migration
    {
        private const int BackfillBatchSize = 5000;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Expand: nullable first (except LegalHold default false — PG 11+ fast ADD).
            // SentAt intentionally omitted — delivery moves to #1180 SubscriptionConstanciaDeliveries.
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    ADD COLUMN IF NOT EXISTS "DecidedAt" timestamp with time zone NULL,
                    ADD COLUMN IF NOT EXISTS "EffectiveAt" timestamp with time zone NULL,
                    ADD COLUMN IF NOT EXISTS "RetainUntil" date NULL,
                    ADD COLUMN IF NOT EXISTS "LegalHold" boolean NOT NULL DEFAULT FALSE;
                """);

            // Temporary BEFORE INSERT fill so older app instances cannot leave NULLs during the expand window (#827).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_insert_fill()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NEW."DecidedAt" IS NULL THEN
                        NEW."DecidedAt" := NEW."RequestedAt";
                    END IF;
                    IF NEW."EffectiveAt" IS NULL THEN
                        NEW."EffectiveAt" := COALESCE(NEW."DecidedAt", NEW."RequestedAt");
                    END IF;
                    IF NEW."RetainUntil" IS NULL THEN
                        NEW."RetainUntil" := (
                            (NEW."CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date
                            + INTERVAL '5 years'
                        )::date;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_insert_fill
                    BEFORE INSERT ON public."SubscriptionConstancias"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.subscription_constancia_retention_insert_fill();
                """);

            // Append-only audit of LegalHold / RetainUntil changes (StoreLegalHoldEvents pattern).
            migrationBuilder.Sql(
                """
                CREATE TABLE IF NOT EXISTS public."SubscriptionConstanciaRetentionEvents" (
                    "Id" uuid NOT NULL,
                    "ConstanciaId" uuid NOT NULL,
                    "StoreId" uuid NOT NULL,
                    "Action" character varying(32) NOT NULL,
                    "Reason" character varying(128) NULL,
                    "Actor" uuid NULL,
                    "PrevRetainUntil" date NULL,
                    "NewRetainUntil" date NULL,
                    "At" timestamp with time zone NOT NULL,
                    CONSTRAINT "PK_SubscriptionConstanciaRetentionEvents" PRIMARY KEY ("Id"),
                    CONSTRAINT "CK_SubscriptionConstanciaRetentionEvents_Action"
                        CHECK ("Action" IN ('SetHold', 'ClearHold', 'ExtendRetainUntil'))
                );
                CREATE INDEX IF NOT EXISTS "IX_SubscriptionConstanciaRetentionEvents_ConstanciaId_At"
                    ON public."SubscriptionConstanciaRetentionEvents" ("ConstanciaId", "At");
                """);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."SubscriptionConstanciaRetentionEvents_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'SubscriptionConstanciaRetentionEvents is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END
                $fn$;

                DROP TRIGGER IF EXISTS "trg_SubscriptionConstanciaRetentionEvents_append_only"
                    ON public."SubscriptionConstanciaRetentionEvents";
                CREATE TRIGGER "trg_SubscriptionConstanciaRetentionEvents_append_only"
                    BEFORE INSERT OR UPDATE OR DELETE ON public."SubscriptionConstanciaRetentionEvents"
                    FOR EACH ROW
                    EXECUTE FUNCTION public."SubscriptionConstanciaRetentionEvents_guard"();

                CREATE OR REPLACE FUNCTION public."SubscriptionConstanciaRetentionEvents_block_truncate"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    RAISE EXCEPTION 'SubscriptionConstanciaRetentionEvents is append-only: TRUNCATE is not allowed'
                        USING ERRCODE = '42501';
                END
                $fn$;

                DROP TRIGGER IF EXISTS "trg_SubscriptionConstanciaRetentionEvents_block_truncate"
                    ON public."SubscriptionConstanciaRetentionEvents";
                CREATE TRIGGER "trg_SubscriptionConstanciaRetentionEvents_block_truncate"
                    BEFORE TRUNCATE ON public."SubscriptionConstanciaRetentionEvents"
                    FOR EACH STATEMENT
                    EXECUTE FUNCTION public."SubscriptionConstanciaRetentionEvents_block_truncate"();
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT ON TABLE public."SubscriptionConstanciaRetentionEvents" TO arggon_app;
                        REVOKE INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionConstanciaRetentionEvents" FROM arggon_app;
                    END IF;
                END $$;
                """);

            // Commit-per-batch backfill outside the migration transaction.
            // H3: DecidedAt/EffectiveAt backfilled from RequestedAt (approximation for existing rows).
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

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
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

            // Architect H2 / QA: minimum +5y floor. NOT VALID then VALIDATE.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt"
                    CHECK (
                        "RetainUntil" >= ((("CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date
                            + INTERVAL '5 years')::date)
                    ) NOT VALID;
                """);

            // Narrow UPDATE: only RetainUntil + LegalHold. No table-level UPDATE.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        GRANT UPDATE ("RetainUntil", "LegalHold")
                            ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                    END IF;
                END $$;
                """);

            // Freeze + DELETE + TRUNCATE + audit triggers (pinned search_path).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_freeze()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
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

                    -- LegalHold clear only via DEFINER release (sets app.constancia_allow_legal_hold_release).
                    IF OLD."LegalHold" IS TRUE AND NEW."LegalHold" IS NOT TRUE THEN
                        IF current_setting('app.constancia_allow_legal_hold_release', true) IS DISTINCT FROM '1' THEN
                            RAISE EXCEPTION 'SubscriptionConstancias.LegalHold clear requires subscription_constancia_release_legal_hold.'
                                USING ERRCODE = 'integrity_constraint_violation';
                        END IF;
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

                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_delete_guard()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NOT (OLD."RetainUntil" <= CURRENT_DATE AND OLD."LegalHold" IS FALSE) THEN
                        RAISE EXCEPTION 'SubscriptionConstancias DELETE blocked: RetainUntil must be <= today and LegalHold false.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;
                    RETURN OLD;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_delete_guard
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_delete_guard
                    BEFORE DELETE ON public."SubscriptionConstancias"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.subscription_constancia_retention_delete_guard();

                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_block_truncate()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    RAISE EXCEPTION 'SubscriptionConstancias TRUNCATE is not allowed.'
                        USING ERRCODE = '42501';
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_block_truncate
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_block_truncate
                    BEFORE TRUNCATE ON public."SubscriptionConstancias"
                    FOR EACH STATEMENT
                    EXECUTE FUNCTION public.subscription_constancia_retention_block_truncate();

                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_audit()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NEW."LegalHold" IS TRUE AND OLD."LegalHold" IS NOT TRUE THEN
                        INSERT INTO public."SubscriptionConstanciaRetentionEvents" (
                            "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                            "PrevRetainUntil", "NewRetainUntil", "At")
                        VALUES (
                            gen_random_uuid(), NEW."Id", NEW."StoreId", 'SetHold', NULL, NULL,
                            NULL, NULL, clock_timestamp());
                    END IF;

                    IF NEW."RetainUntil" > OLD."RetainUntil" THEN
                        INSERT INTO public."SubscriptionConstanciaRetentionEvents" (
                            "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                            "PrevRetainUntil", "NewRetainUntil", "At")
                        VALUES (
                            gen_random_uuid(), NEW."Id", NEW."StoreId", 'ExtendRetainUntil', NULL, NULL,
                            OLD."RetainUntil", NEW."RetainUntil", clock_timestamp());
                    END IF;

                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_audit
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_audit
                    AFTER UPDATE OF "LegalHold", "RetainUntil" ON public."SubscriptionConstancias"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.subscription_constancia_retention_audit();
                """);

            // DEFINER release: NOLOGIN owner (migrator), search_path pg_catalog first, EXECUTE withheld.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_release_legal_hold(
                    p_id uuid,
                    p_reason text,
                    p_actor uuid DEFAULT NULL
                )
                RETURNS void
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_store uuid;
                    v_updated int;
                    v_reason text;
                BEGIN
                    v_reason := nullif(btrim(COALESCE(p_reason, '')), '');
                    IF p_id IS NULL OR v_reason IS NULL THEN
                        RAISE EXCEPTION 'Constancia id and non-empty reason are required.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF char_length(v_reason) > 128 THEN
                        RAISE EXCEPTION 'Clear reason must be at most 128 characters.'
                            USING ERRCODE = '22023';
                    END IF;

                    PERFORM set_config('app.constancia_allow_legal_hold_release', '1', true);

                    UPDATE public."SubscriptionConstancias" c
                       SET "LegalHold" = FALSE
                     WHERE c."Id" = p_id
                       AND c."LegalHold" IS TRUE
                    RETURNING c."StoreId" INTO v_store;

                    GET DIAGNOSTICS v_updated = ROW_COUNT;
                    IF v_updated <> 1 THEN
                        RAISE EXCEPTION 'Constancia legal-hold release refused (missing or not on hold).'
                            USING ERRCODE = 'P0002';
                    END IF;

                    INSERT INTO public."SubscriptionConstanciaRetentionEvents" (
                        "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                        "PrevRetainUntil", "NewRetainUntil", "At")
                    VALUES (
                        gen_random_uuid(), p_id, v_store, 'ClearHold', v_reason, p_actor,
                        NULL, NULL, clock_timestamp());
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.subscription_constancia_release_legal_hold(uuid, text, uuid) FROM PUBLIC;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE ALL ON FUNCTION public.subscription_constancia_release_legal_hold(uuid, text, uuid)
                            FROM arggon_app;
                    END IF;
                END $$;
                """);

            // Indexes CONCURRENTLY on existing table.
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
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."IX_SubscriptionConstancias_StoreId";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

            // #827: VALIDATE RetainUntil+5y CHECK; IS NOT NULL CHECKs → VALIDATE → SET NOT NULL → drop helpers.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt";
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_DecidedAt_NotNull"
                    CHECK ("DecidedAt" IS NOT NULL) NOT VALID;
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_EffectiveAt_NotNull"
                    CHECK ("EffectiveAt" IS NOT NULL) NOT VALID;
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_NotNull"
                    CHECK ("RetainUntil" IS NOT NULL) NOT VALID;
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_NotNull";
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    ALTER COLUMN "DecidedAt" SET NOT NULL,
                    ALTER COLUMN "EffectiveAt" SET NOT NULL,
                    ALTER COLUMN "RetainUntil" SET NOT NULL;
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_NotNull";
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_insert_fill();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_audit
                    ON public."SubscriptionConstancias";
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_freeze
                    ON public."SubscriptionConstancias";
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_delete_guard
                    ON public."SubscriptionConstancias";
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_block_truncate
                    ON public."SubscriptionConstancias";
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_audit();
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_freeze();
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_delete_guard();
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_block_truncate();
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_insert_fill();
                DROP FUNCTION IF EXISTS public.subscription_constancia_release_legal_hold(uuid, text, uuid);
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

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
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_NotNull";
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_SubscriptionConstanciaRetentionEvents_block_truncate"
                    ON public."SubscriptionConstanciaRetentionEvents";
                DROP TRIGGER IF EXISTS "trg_SubscriptionConstanciaRetentionEvents_append_only"
                    ON public."SubscriptionConstanciaRetentionEvents";
                DROP FUNCTION IF EXISTS public."SubscriptionConstanciaRetentionEvents_block_truncate"();
                DROP FUNCTION IF EXISTS public."SubscriptionConstanciaRetentionEvents_guard"();
                DROP TABLE IF EXISTS public."SubscriptionConstanciaRetentionEvents";
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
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
