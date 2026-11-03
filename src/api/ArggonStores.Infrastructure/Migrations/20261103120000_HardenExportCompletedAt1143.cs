using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1143 Security follow-up to #1140 (+ Reviewer M1 / Security P2): arggon_app has SELECT
    /// only on StoreOperationalPurgeStates. All writes go through migrator-owned SECURITY DEFINER
    /// helpers (pinned search_path=pg_catalog, public; app.store_id GUC bind; EXECUTE revoked from
    /// PUBLIC / granted only to arggon_app):
    ///   purge_state_mark_export_completed — create/re-arm episode + first ExportCompletedAt + audit
    ///   purge_state_ensure_pending — create Pending row for current episode (no rebind)
    ///   purge_state_transition — status / checkpoint / ConsumedAuthorizationId transitions
    /// INSERT null-guard trigger kept as defense (search_path pinned with pg_catalog first).
    /// Expand-only; reversible Down restores prior table grants and drops helpers + trigger.
    /// </summary>
    public partial class HardenExportCompletedAt1143 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.purge_state_mark_export_completed(
                    p_store_id uuid,
                    p_suspended_at timestamptz,
                    p_purge_eligible_at timestamptz,
                    p_actor_oid text,
                    p_actor_tid text,
                    p_correlation_id uuid
                )
                RETURNS TABLE (
                    "WasSet" boolean,
                    "AuditId" uuid,
                    "CompletedAt" timestamptz,
                    "Rearmed" boolean
                )
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_ctx_text text;
                    v_ctx_store uuid;
                    v_actor_oid text;
                    v_actor_tid text;
                    v_now timestamptz;
                    v_export_at timestamptz;
                    v_audit_id uuid;
                    v_correlation uuid;
                    v_rearmed boolean := false;
                    v_status integer;
                    v_after jsonb;
                BEGIN
                    -- H1 / #1124: bind to ambient RunAs store GUC (transaction-local app.store_id).
                    v_ctx_text := nullif(btrim(COALESCE(current_setting('app.store_id', true), '')), '');
                    IF v_ctx_text IS NULL THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END IF;
                    BEGIN
                        v_ctx_store := v_ctx_text::uuid;
                    EXCEPTION WHEN invalid_text_representation OR data_exception THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END;
                    IF v_ctx_store = '00000000-0000-0000-0000-000000000000'::uuid THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_store_id IS NULL OR p_store_id IS DISTINCT FROM v_ctx_store THEN
                        RAISE EXCEPTION 'Store context mismatch.'
                            USING ERRCODE = '22023';
                    END IF;

                    IF p_suspended_at IS NULL OR p_purge_eligible_at IS NULL THEN
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_purge_eligible_at < p_suspended_at THEN
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;

                    v_actor_oid := btrim(COALESCE(p_actor_oid, ''));
                    v_actor_tid := btrim(COALESCE(p_actor_tid, ''));
                    IF v_actor_oid = '' OR v_actor_tid = '' THEN
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;

                    IF NOT EXISTS (
                        SELECT 1 FROM public."Stores" s WHERE s."Id" = p_store_id
                    ) THEN
                        RAISE EXCEPTION 'Store not found.'
                            USING ERRCODE = 'P0002';
                    END IF;

                    v_now := clock_timestamp();
                    v_correlation := COALESCE(
                        NULLIF(p_correlation_id, '00000000-0000-0000-0000-000000000000'::uuid),
                        gen_random_uuid());

                    -- Race-safe create: concurrent first exports must not PK-conflict.
                    INSERT INTO public."StoreOperationalPurgeStates"
                        ("StoreId", "SuspendedAt", "PurgeEligibleAt", "ExportCompletedAt",
                         "Status", "LastCompletedStep", "CountsJson", "CreatedAt", "UpdatedAt",
                         "ConsumedAuthorizationId")
                    VALUES
                        (p_store_id, p_suspended_at, p_purge_eligible_at, NULL,
                         0, NULL, NULL, v_now, v_now, NULL) -- Pending
                    ON CONFLICT ("StoreId") DO NOTHING;

                    SELECT s."Status"
                      INTO v_status
                      FROM public."StoreOperationalPurgeStates" s
                     WHERE s."StoreId" = p_store_id
                     FOR UPDATE;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'StoreOperationalPurgeStates row missing after upsert'
                            USING ERRCODE = 'P0002';
                    END IF;

                    IF EXISTS (
                        SELECT 1 FROM public."StoreOperationalPurgeStates" s
                         WHERE s."StoreId" = p_store_id
                           AND s."SuspendedAt" IS DISTINCT FROM p_suspended_at
                    ) THEN
                        IF v_status = 4 THEN -- Purged
                            RAISE EXCEPTION 'Invalid purge authorization request.'
                                USING ERRCODE = '22023';
                        END IF;
                        -- Fail closed across episodes: clear ExportCompletedAt / auth / checkpoints.
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "SuspendedAt" = p_suspended_at,
                               "PurgeEligibleAt" = p_purge_eligible_at,
                               "ExportCompletedAt" = NULL,
                               "ConsumedAuthorizationId" = NULL,
                               "Status" = 0, -- Pending
                               "LastCompletedStep" = NULL,
                               "CountsJson" = NULL,
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id
                           AND "Status" IS DISTINCT FROM 4; -- not Purged
                        v_rearmed := true;
                    END IF;

                    -- Atomic first write (P3): only the winner of WHERE ExportCompletedAt IS NULL sets it.
                    UPDATE public."StoreOperationalPurgeStates"
                       SET "ExportCompletedAt" = v_now,
                           "UpdatedAt" = v_now
                     WHERE "StoreId" = p_store_id
                       AND "ExportCompletedAt" IS NULL
                       AND "SuspendedAt" = p_suspended_at
                    RETURNING "ExportCompletedAt" INTO v_export_at;

                    IF FOUND THEN
                        v_audit_id := gen_random_uuid();
                        v_after := jsonb_build_object(
                            'storeId', p_store_id,
                            'suspendedAt', p_suspended_at,
                            'exportCompletedAt', v_export_at,
                            'rearmed', v_rearmed);

                        INSERT INTO public."PlatformAudits"
                            ("Id", "AtUtc", "ActorOid", "ActorTid", "Action", "ResourceType", "ResourceId",
                             "AuthTime", "AmrSummary", "AcrsSummary", "Reason", "CorrelationId",
                             "BeforeJson", "AfterJson")
                        VALUES
                            (v_audit_id,
                             v_now,
                             v_actor_oid,
                             v_actor_tid,
                             'retention.operational-purge.export-completed',
                             'StoreOperationalPurgeState',
                             p_store_id::text,
                             NULL,
                             NULL,
                             NULL,
                             'merchant-export-completed',
                             v_correlation,
                             NULL,
                             v_after);

                        "WasSet" := true;
                        "AuditId" := v_audit_id;
                        "CompletedAt" := v_export_at;
                        "Rearmed" := v_rearmed;
                        RETURN NEXT;
                        RETURN;
                    END IF;

                    -- No-op / lost race: surface existing timestamp, no extra audit row.
                    SELECT s."ExportCompletedAt"
                      INTO v_export_at
                      FROM public."StoreOperationalPurgeStates" s
                     WHERE s."StoreId" = p_store_id;

                    "WasSet" := false;
                    "AuditId" := NULL;
                    "CompletedAt" := v_export_at;
                    "Rearmed" := v_rearmed;
                    RETURN NEXT;
                END
                $fn$;
                """);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.purge_state_ensure_pending(
                    p_store_id uuid,
                    p_suspended_at timestamptz,
                    p_purge_eligible_at timestamptz
                )
                RETURNS void
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_ctx_text text;
                    v_ctx_store uuid;
                    v_now timestamptz;
                BEGIN
                    v_ctx_text := nullif(btrim(COALESCE(current_setting('app.store_id', true), '')), '');
                    IF v_ctx_text IS NULL THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END IF;
                    BEGIN
                        v_ctx_store := v_ctx_text::uuid;
                    EXCEPTION WHEN invalid_text_representation OR data_exception THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END;
                    IF v_ctx_store = '00000000-0000-0000-0000-000000000000'::uuid THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_store_id IS NULL OR p_store_id IS DISTINCT FROM v_ctx_store THEN
                        RAISE EXCEPTION 'Store context mismatch.'
                            USING ERRCODE = '22023';
                    END IF;

                    IF p_suspended_at IS NULL OR p_purge_eligible_at IS NULL THEN
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_purge_eligible_at < p_suspended_at THEN
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;

                    IF NOT EXISTS (
                        SELECT 1 FROM public."Stores" s WHERE s."Id" = p_store_id
                    ) THEN
                        RAISE EXCEPTION 'Store not found.'
                            USING ERRCODE = 'P0002';
                    END IF;

                    v_now := clock_timestamp();
                    -- Create only. Never rebind SuspendedAt / ExportCompletedAt on an existing row
                    -- (episode re-arm belongs to purge_state_mark_export_completed).
                    INSERT INTO public."StoreOperationalPurgeStates"
                        ("StoreId", "SuspendedAt", "PurgeEligibleAt", "ExportCompletedAt",
                         "Status", "LastCompletedStep", "CountsJson", "CreatedAt", "UpdatedAt",
                         "ConsumedAuthorizationId")
                    VALUES
                        (p_store_id, p_suspended_at, p_purge_eligible_at, NULL,
                         0, NULL, NULL, v_now, v_now, NULL)
                    ON CONFLICT ("StoreId") DO NOTHING;
                END
                $fn$;
                """);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.purge_state_transition(
                    p_store_id uuid,
                    p_action text,
                    p_last_step text,
                    p_counts_json text,
                    p_authorization_id uuid
                )
                RETURNS void
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_ctx_text text;
                    v_ctx_store uuid;
                    v_now timestamptz;
                    v_status integer;
                    v_action text;
                    v_step text;
                BEGIN
                    v_ctx_text := nullif(btrim(COALESCE(current_setting('app.store_id', true), '')), '');
                    IF v_ctx_text IS NULL THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END IF;
                    BEGIN
                        v_ctx_store := v_ctx_text::uuid;
                    EXCEPTION WHEN invalid_text_representation OR data_exception THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END;
                    IF v_ctx_store = '00000000-0000-0000-0000-000000000000'::uuid THEN
                        RAISE EXCEPTION 'Store context is required.'
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_store_id IS NULL OR p_store_id IS DISTINCT FROM v_ctx_store THEN
                        RAISE EXCEPTION 'Store context mismatch.'
                            USING ERRCODE = '22023';
                    END IF;

                    v_action := lower(btrim(COALESCE(p_action, '')));
                    IF v_action = '' THEN
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;

                    SELECT s."Status"
                      INTO v_status
                      FROM public."StoreOperationalPurgeStates" s
                     WHERE s."StoreId" = p_store_id
                     FOR UPDATE;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'StoreOperationalPurgeStates row missing'
                            USING ERRCODE = 'P0002';
                    END IF;

                    v_now := clock_timestamp();
                    v_step := nullif(btrim(COALESCE(p_last_step, '')), '');

                    IF v_action = 'begin_archiving' THEN
                        IF v_status = 4 THEN
                            RAISE EXCEPTION 'Episode already purged.'
                                USING ERRCODE = '22023';
                        END IF;
                        IF v_status NOT IN (0, 1, 5) THEN -- Pending, Archiving, Failed
                            RAISE EXCEPTION 'Cannot begin archiving from current status.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "Status" = 1, -- Archiving
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSIF v_action = 'mark_archived' THEN
                        IF v_status NOT IN (1, 2) THEN -- Archiving, Archived
                            RAISE EXCEPTION 'Cannot mark archived from current status.'
                                USING ERRCODE = '22023';
                        END IF;
                        IF v_step IS NULL THEN
                            RAISE EXCEPTION 'LastCompletedStep is required.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "Status" = 2, -- Archived
                               "LastCompletedStep" = v_step,
                               "CountsJson" = COALESCE(NULLIF(btrim(p_counts_json), '')::jsonb, "CountsJson"),
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSIF v_action = 'begin_purging' THEN
                        IF v_status NOT IN (2, 3) THEN -- Archived, Purging
                            RAISE EXCEPTION 'Cannot begin purging from current status.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "Status" = 3, -- Purging
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSIF v_action = 'mark_purged' THEN
                        IF v_status NOT IN (3, 4) THEN -- Purging, Purged
                            RAISE EXCEPTION 'Cannot mark purged from current status.'
                                USING ERRCODE = '22023';
                        END IF;
                        IF v_step IS NULL THEN
                            RAISE EXCEPTION 'LastCompletedStep is required.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "Status" = 4, -- Purged
                               "LastCompletedStep" = v_step,
                               "CountsJson" = COALESCE(NULLIF(btrim(p_counts_json), '')::jsonb, "CountsJson"),
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSIF v_action = 'mark_failed' THEN
                        IF v_status = 4 THEN
                            RAISE EXCEPTION 'Cannot fail a purged episode.'
                                USING ERRCODE = '22023';
                        END IF;
                        IF v_step IS NULL THEN
                            RAISE EXCEPTION 'LastCompletedStep is required.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "Status" = 5, -- Failed
                               "LastCompletedStep" = v_step,
                               "CountsJson" = COALESCE(NULLIF(btrim(p_counts_json), '')::jsonb, "CountsJson"),
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSIF v_action = 'checkpoint' THEN
                        IF v_step IS NULL THEN
                            RAISE EXCEPTION 'LastCompletedStep is required.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "LastCompletedStep" = v_step,
                               "CountsJson" = COALESCE(NULLIF(btrim(p_counts_json), '')::jsonb, "CountsJson"),
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSIF v_action = 'record_authorization_consumed' THEN
                        IF p_authorization_id IS NULL
                           OR p_authorization_id = '00000000-0000-0000-0000-000000000000'::uuid THEN
                            RAISE EXCEPTION 'AuthorizationId is required.'
                                USING ERRCODE = '22023';
                        END IF;
                        UPDATE public."StoreOperationalPurgeStates"
                           SET "ConsumedAuthorizationId" = p_authorization_id,
                               "UpdatedAt" = v_now
                         WHERE "StoreId" = p_store_id;

                    ELSE
                        RAISE EXCEPTION 'Invalid purge authorization request.'
                            USING ERRCODE = '22023';
                    END IF;
                END
                $fn$;
                """);

            migrationBuilder.Sql(
                """
                REVOKE ALL ON FUNCTION public.purge_state_mark_export_completed(
                    uuid, timestamptz, timestamptz, text, text, uuid
                ) FROM PUBLIC;
                REVOKE ALL ON FUNCTION public.purge_state_ensure_pending(
                    uuid, timestamptz, timestamptz
                ) FROM PUBLIC;
                REVOKE ALL ON FUNCTION public.purge_state_transition(
                    uuid, text, text, text, uuid
                ) FROM PUBLIC;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT EXECUTE ON FUNCTION public.purge_state_mark_export_completed(
                            uuid, timestamptz, timestamptz, text, text, uuid
                        ) TO arggon_app;
                        GRANT EXECUTE ON FUNCTION public.purge_state_ensure_pending(
                            uuid, timestamptz, timestamptz
                        ) TO arggon_app;
                        GRANT EXECUTE ON FUNCTION public.purge_state_transition(
                            uuid, text, text, text, uuid
                        ) TO arggon_app;
                    END IF;
                END $$;
                """);

            // Defense in depth: reject forged ExportCompletedAt on INSERT even if INSERT is re-granted.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."StoreOperationalPurgeStates_export_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public, pg_temp
                AS $$
                DECLARE
                    v_owner name;
                BEGIN
                    -- EF / DEFINER may INSERT naming ExportCompletedAt with NULL; reject forged
                    -- non-NULL from non-owner. Column/table UPDATE grants are revoked for the app;
                    -- SECURITY DEFINER helpers run as owner and can set the column.
                    IF NEW."ExportCompletedAt" IS NOT NULL THEN
                        SELECT pg_get_userbyid(c.relowner) INTO v_owner
                          FROM pg_class c WHERE c.oid = TG_RELID;
                        IF current_user IS DISTINCT FROM v_owner
                           AND NOT EXISTS (
                               SELECT 1 FROM pg_roles r
                               WHERE r.rolname = current_user AND r.rolsuper
                           ) THEN
                            RAISE EXCEPTION 'StoreOperationalPurgeStates: ExportCompletedAt must be NULL on insert'
                                USING ERRCODE = '42501';
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;

                DROP TRIGGER IF EXISTS "trg_StoreOperationalPurgeStates_export_guard"
                    ON public."StoreOperationalPurgeStates";
                CREATE TRIGGER "trg_StoreOperationalPurgeStates_export_guard"
                BEFORE INSERT ON public."StoreOperationalPurgeStates"
                FOR EACH ROW EXECUTE FUNCTION public."StoreOperationalPurgeStates_export_guard"();
                """);

            // SELECT only — no INSERT/UPDATE for arggon_app (Security P2 / Reviewer M1).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER
                            ON TABLE public."StoreOperationalPurgeStates" FROM arggon_app;
                        GRANT SELECT ON TABLE public."StoreOperationalPurgeStates" TO arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_StoreOperationalPurgeStates_export_guard"
                    ON public."StoreOperationalPurgeStates";
                DROP FUNCTION IF EXISTS public."StoreOperationalPurgeStates_export_guard"();
                """);

            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS public.purge_state_transition(
                    uuid, text, text, text, uuid
                );
                DROP FUNCTION IF EXISTS public.purge_state_ensure_pending(
                    uuid, timestamptz, timestamptz
                );
                DROP FUNCTION IF EXISTS public.purge_state_mark_export_completed(
                    uuid, timestamptz, timestamptz, text, text, uuid
                );
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE ALL ON TABLE public."StoreOperationalPurgeStates" FROM arggon_app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE public."StoreOperationalPurgeStates" TO arggon_app;
                        REVOKE DELETE ON TABLE public."StoreOperationalPurgeStates" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."StoreOperationalPurgeStates" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }
    }
}
