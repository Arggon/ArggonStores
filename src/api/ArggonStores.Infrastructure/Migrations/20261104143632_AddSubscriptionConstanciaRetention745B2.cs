using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 constancia retention/purge (task-745-b2-constancia-retention-purge):
    /// expand RetainUntil / LegalHold / DecidedAt / EffectiveAt on SubscriptionConstancias.
    /// Batched backfill (DecidedAt/EffectiveAt ≈ RequestedAt — documented approximation);
    /// CHECK RetainUntil &gt;= ART(CreatedAt)+5y NOT VALID→VALIDATE; IS NOT NULL CHECKs VALIDATED here;
    /// SET NOT NULL deferred to 20261104150000 (keeps insert-fill for rolling deploy; Architect M4); after #1180 145407 in sort order.
    /// H10: REVOKE CREATE ON SCHEMA public FROM PUBLIC (idempotent; migrator re-GRANTed CREATE if needed).
    /// DEFINER functions explicitly OWNER TO existing migrator-owned DEFINER role (#1124/#1150 / Security P3).
    /// column UPDATE grants (RetainUntil + LegalHold; SentAt dropped → #1180);
    /// BEFORE UPDATE freeze: LegalHold true→false requires same-txn ClearHold audit (CreatedXactId = pg_current_xact_id(), not xmin — QA/Architect H8 / Reviewer L-1);
    /// BEFORE DELETE (RetainUntil &lt; ART today AND NOT LegalHold AND StoreId present); BEFORE TRUNCATE raises;
    /// append-only SubscriptionConstanciaRetentionEvents (Reason+Actor NOT NULL; CreatedXactId xid8 forced on INSERT; StoreId index; no FK — audit outlives purge);
    /// audit AFTER trigger SECURITY DEFINER; DEFINER release (controlled reason code + required actor);
    /// CONCURRENTLY indexes; lock_timeout 5s; Down refuses while any LegalHold=true and keeps audit table.
    /// Long-retention store-scoped purge deferred to task-745-b2-constancia-retention-purge-2.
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
                -- No FK to SubscriptionConstancias: audit must outlive purged rows (Reviewer L-b).
                CREATE TABLE IF NOT EXISTS public."SubscriptionConstanciaRetentionEvents" (
                    "Id" uuid NOT NULL,
                    "ConstanciaId" uuid NOT NULL,
                    "StoreId" uuid NOT NULL,
                    "Action" character varying(32) NOT NULL,
                    "Reason" character varying(64) NOT NULL,
                    "Actor" uuid NOT NULL,
                    "PrevRetainUntil" date NULL,
                    "NewRetainUntil" date NULL,
                    "At" timestamp with time zone NOT NULL,
                    -- Top-level xid at INSERT (DEFAULT + BEFORE INSERT force). Guard matches this, not xmin,
                    -- so SAVEPOINT / plpgsql EXCEPTION / EF nested savepoints still satisfy same-txn ClearHold.
                    "CreatedXactId" xid8 NOT NULL DEFAULT pg_current_xact_id(),
                    CONSTRAINT "PK_SubscriptionConstanciaRetentionEvents" PRIMARY KEY ("Id"),
                    CONSTRAINT "CK_SubscriptionConstanciaRetentionEvents_Action"
                        CHECK ("Action" IN ('SetHold', 'ClearHold', 'ExtendRetainUntil')),
                    CONSTRAINT "CK_SubscriptionConstanciaRetentionEvents_Reason"
                        CHECK ("Reason" IN (
                            'Litigation', 'RegulatoryRequest', 'InternalInvestigation', 'ContadorHold',
                            'SetHold', 'ExtendRetainUntil'))
                );
                CREATE INDEX IF NOT EXISTS "IX_SubscriptionConstanciaRetentionEvents_ConstanciaId_At"
                    ON public."SubscriptionConstanciaRetentionEvents" ("ConstanciaId", "At");
                CREATE INDEX IF NOT EXISTS "IX_SubscriptionConstanciaRetentionEvents_StoreId"
                    ON public."SubscriptionConstanciaRetentionEvents" ("StoreId");
                COMMENT ON COLUMN public."SubscriptionConstanciaRetentionEvents"."CreatedXactId" IS
                  'Top-level pg_current_xact_id() at INSERT (forced by BEFORE INSERT). Freeze clear matches this, not xmin, so savepoint/subtransaction ClearHold still satisfies same-txn audit (#1170/#1187 pattern).';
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
                        -- Never trust a caller-supplied xid (Architect H8 / #1187): always top-level xid.
                        NEW."CreatedXactId" := pg_current_xact_id();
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

            // #827 IS NOT NULL recipe: ADD … NOT VALID before CONCURRENTLY so VALIDATE runs in a
            // later transaction (SHARE UPDATE EXCLUSIVE only). Same pattern as RetainUntil_GeCreatedArt.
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

                    -- LegalHold clear only when a ClearHold audit row was inserted in this transaction
                    -- (DEFINER release inserts it before UPDATE; app has no INSERT on RetentionEvents).
                    -- Match CreatedXactId (top-level xid). System row-header xid is the subxact id inside SAVEPOINT.
                    IF OLD."LegalHold" IS TRUE AND NEW."LegalHold" IS NOT TRUE THEN
                        IF NOT EXISTS (
                            SELECT 1
                            FROM public."SubscriptionConstanciaRetentionEvents" e
                            WHERE e."ConstanciaId" = NEW."Id"
                              AND e."Action" = 'ClearHold'
                              AND e."CreatedXactId" = pg_current_xact_id()
                        ) THEN
                            RAISE EXCEPTION 'SubscriptionConstancias.LegalHold clear requires subscription_constancia_release_legal_hold (same-txn ClearHold audit).'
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
                    -- Store-scoped row (ADR-0008); expire strictly before ART today (Reviewer L-d / Legal ART).
                    IF OLD."StoreId" IS NULL
                       OR NOT (
                            OLD."RetainUntil" < ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date)
                            AND OLD."LegalHold" IS FALSE
                       ) THEN
                        RAISE EXCEPTION 'SubscriptionConstancias DELETE blocked: RetainUntil must be < ART today, LegalHold false, StoreId present.'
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

                -- SECURITY DEFINER so arggon_app UPDATEs of LegalHold/RetainUntil can write audit
                -- despite INSERT revoke on RetentionEvents (Architect M5 / Reviewer N1).
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_audit()
                RETURNS trigger
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public, pg_temp
                AS $fn$
                BEGIN
                    IF NEW."LegalHold" IS TRUE AND OLD."LegalHold" IS NOT TRUE THEN
                        INSERT INTO public."SubscriptionConstanciaRetentionEvents" (
                            "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                            "PrevRetainUntil", "NewRetainUntil", "At")
                        VALUES (
                            gen_random_uuid(), NEW."Id", NEW."StoreId", 'SetHold', 'SetHold',
                            '00000000-0000-0000-0000-000000000001'::uuid,
                            NULL, NULL, clock_timestamp());
                    END IF;

                    IF NEW."RetainUntil" > OLD."RetainUntil" THEN
                        INSERT INTO public."SubscriptionConstanciaRetentionEvents" (
                            "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                            "PrevRetainUntil", "NewRetainUntil", "At")
                        VALUES (
                            gen_random_uuid(), NEW."Id", NEW."StoreId", 'ExtendRetainUntil', 'ExtendRetainUntil',
                            '00000000-0000-0000-0000-000000000001'::uuid,
                            OLD."RetainUntil", NEW."RetainUntil", clock_timestamp());
                    END IF;

                    RETURN NEW;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.subscription_constancia_retention_audit() FROM PUBLIC;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_audit
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_audit
                    AFTER UPDATE OF "LegalHold", "RetainUntil" ON public."SubscriptionConstancias"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.subscription_constancia_retention_audit();
                """);

            // DEFINER release: NOLOGIN owner (migrator), search_path pg_catalog, public, pg_temp (pg_temp last), EXECUTE withheld.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_release_legal_hold(
                    p_id uuid,
                    p_reason text,
                    p_actor uuid
                )
                RETURNS void
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public, pg_temp
                AS $fn$
                DECLARE
                    v_store uuid;
                    v_updated int;
                    v_reason text;
                BEGIN
                    v_reason := nullif(btrim(COALESCE(p_reason, '')), '');
                    IF p_id IS NULL OR v_reason IS NULL OR p_actor IS NULL THEN
                        RAISE EXCEPTION 'Constancia id, controlled reason code, and actor are required.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF v_reason NOT IN (
                        'Litigation', 'RegulatoryRequest', 'InternalInvestigation', 'ContadorHold'
                    ) THEN
                        RAISE EXCEPTION 'Clear reason must be a controlled LegalHoldReasonCode name.'
                            USING ERRCODE = '22023';
                    END IF;

                    SELECT c."StoreId" INTO v_store
                    FROM public."SubscriptionConstancias" c
                    WHERE c."Id" = p_id AND c."LegalHold" IS TRUE
                    FOR UPDATE;
                    IF v_store IS NULL THEN
                        RAISE EXCEPTION 'Constancia legal-hold release refused (missing or not on hold).'
                            USING ERRCODE = 'P0002';
                    END IF;

                    -- Insert ClearHold first so the freeze trigger sees same-txn audit (no session GUC).
                    INSERT INTO public."SubscriptionConstanciaRetentionEvents" (
                        "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                        "PrevRetainUntil", "NewRetainUntil", "At")
                    VALUES (
                        gen_random_uuid(), p_id, v_store, 'ClearHold', v_reason, p_actor,
                        NULL, NULL, clock_timestamp());

                    UPDATE public."SubscriptionConstancias" c
                       SET "LegalHold" = FALSE
                     WHERE c."Id" = p_id
                       AND c."LegalHold" IS TRUE;

                    GET DIAGNOSTICS v_updated = ROW_COUNT;
                    IF v_updated <> 1 THEN
                        RAISE EXCEPTION 'Constancia legal-hold release refused (concurrent clear).'
                            USING ERRCODE = 'P0002';
                    END IF;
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

                -- Security P3 / #1124/#1150: pin DEFINER owner to the existing migrator-owned
                -- DEFINER role (purge_authorization_mint), falling back to the constancias table owner.
                -- check-app-role asserts that owner is NOLOGIN (bootstrap superusers exempt).
                DO $owner$
                DECLARE
                    v_owner name;
                BEGIN
                    SELECT pg_get_userbyid(p.proowner) INTO v_owner
                    FROM pg_proc p
                    WHERE p.pronamespace = 'public'::regnamespace
                      AND p.prosecdef
                      AND p.proname = 'purge_authorization_mint'
                    LIMIT 1;

                    IF v_owner IS NULL THEN
                        SELECT pg_get_userbyid(c.relowner) INTO v_owner
                        FROM pg_class c
                        WHERE c.oid = 'public."SubscriptionConstancias"'::regclass;
                    END IF;

                    IF v_owner IS NULL THEN
                        RAISE EXCEPTION 'Could not resolve DEFINER owner role for retention functions';
                    END IF;

                    EXECUTE format(
                        'ALTER FUNCTION public.subscription_constancia_retention_audit() OWNER TO %I',
                        v_owner);
                    EXECUTE format(
                        'ALTER FUNCTION public.subscription_constancia_release_legal_hold(uuid, text, uuid) OWNER TO %I',
                        v_owner);
                END
                $owner$;
                """);

            // Architect H10: idempotent REVOKE CREATE FROM PUBLIC (PG ≤ 14 default).
            // Re-GRANT CREATE to the migrator when PUBLIC was their only path (d3 D09).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                REVOKE CREATE ON SCHEMA public FROM PUBLIC;
                DO $h10$
                BEGIN
                    IF NOT has_schema_privilege(current_user, 'public', 'CREATE') THEN
                        EXECUTE format('GRANT CREATE ON SCHEMA public TO %I', current_user);
                    END IF;
                END
                $h10$;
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

            // #827: VALIDATE RetainUntil+5y + IS NOT NULL CHECKs (ADDed NOT VALID before CONCURRENTLY). SET NOT NULL → 150000.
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
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_NotNull";
                """);

            // SET NOT NULL → 20261104150000 (Architect M4 keep fill; after #1180 145407).
            // Columns stay nullable here with validated IS NOT NULL CHECKs + fill trigger so old app instances survive.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DO $guard$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM public."SubscriptionConstancias" WHERE "LegalHold" IS TRUE
                    ) THEN
                        RAISE EXCEPTION 'Down refused: SubscriptionConstancias rows still on LegalHold (Architect H5).'
                            USING ERRCODE = 'P0001';
                    END IF;
                END
                $guard$;
                """);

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

            // H10 Down no-op: REVOKE CREATE ON SCHEMA public FROM PUBLIC is intentionally not restored.
            // Keep SubscriptionConstanciaRetentionEvents + guards (hold history must survive Down).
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
