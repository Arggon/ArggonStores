using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1003b-auth Security P2 follow-up: revoke arggon_app INSERT on OperationalPurgeAuthorizations;
    /// mint only via migrator-owned SECURITY DEFINER purge_authorization_mint (pinned search_path,
    /// EXECUTE to arggon_app only, writes PlatformAudits in the same call). Binds p_store_id to
    /// transaction-local GUC app.store_id (set under RunAs / mint path). ExpiresAt exactly +24h.
    /// INSERT must leave ConsumedAt/RunId NULL. Belt CHECK constraints added NOT VALID (validated
    /// in the next migration). Expand-only; reversible Down restores the prior INSERT grant and
    /// drops the function + checks / INSERT guard tightening.
    /// </summary>
    public partial class HardenOperationalPurgeAuthorizationMint1003bAuth : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Pre-check: existing rows must already satisfy the CHECKs (table empty/near-empty on prod).
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    bad_expiry bigint;
                    bad_reason bigint;
                BEGIN
                    SELECT count(*) INTO bad_expiry
                    FROM public."OperationalPurgeAuthorizations"
                    WHERE "ExpiresAt" IS DISTINCT FROM ("ApprovedAt" + interval '24 hours');
                    IF bad_expiry > 0 THEN
                        RAISE EXCEPTION
                            'HardenOperationalPurgeAuthorizationMint1003bAuth: % row(s) violate ExpiresAt Exact24h CHECK',
                            bad_expiry;
                    END IF;

                    SELECT count(*) INTO bad_reason
                    FROM public."OperationalPurgeAuthorizations"
                    WHERE char_length("Reason") > 128;
                    IF bad_reason > 0 THEN
                        RAISE EXCEPTION
                            'HardenOperationalPurgeAuthorizationMint1003bAuth: % row(s) violate Reason length CHECK',
                            bad_reason;
                    END IF;

                END $$;
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE public."OperationalPurgeAuthorizations"
                    ADD CONSTRAINT "CK_OperationalPurgeAuthorizations_ExpiresAt_Exact24h"
                    CHECK ("ExpiresAt" = "ApprovedAt" + interval '24 hours')
                    NOT VALID;

                ALTER TABLE public."OperationalPurgeAuthorizations"
                    ADD CONSTRAINT "CK_OperationalPurgeAuthorizations_Reason_MaxLen"
                    CHECK (char_length("Reason") <= 128)
                    NOT VALID;
                """);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.purge_authorization_mint(
                    p_store_id uuid,
                    p_reason text,
                    p_actor_oid text,
                    p_actor_tid text,
                    p_auth_time bigint,
                    p_amr_summary text,
                    p_acrs_summary text,
                    p_correlation_id uuid
                )
                RETURNS TABLE (
                    "AuthorizationId" uuid,
                    "AuditId" uuid,
                    "ApprovedAt" timestamptz,
                    "ExpiresAt" timestamptz,
                    "ApprovedBy" uuid
                )
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_reason text;
                    v_approved_by uuid;
                    v_approved_at timestamptz;
                    v_expires_at timestamptz;
                    v_auth_id uuid;
                    v_audit_id uuid;
                    v_correlation uuid;
                    v_amr text;
                    v_acrs text;
                    v_after jsonb;
                    v_ctx_text text;
                    v_ctx_store uuid;
                BEGIN
                    -- H1: bind to ambient RunAs store GUC (transaction-local app.store_id).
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

                    v_reason := btrim(COALESCE(p_reason, ''));
                    IF v_reason = '' OR char_length(v_reason) > 128 THEN
                        RAISE EXCEPTION 'Reason is required and must be ≤128 chars.'
                            USING ERRCODE = '22023';
                    END IF;

                    IF NOT EXISTS (
                        SELECT 1 FROM public."Stores" s WHERE s."Id" = p_store_id
                    ) THEN
                        RAISE EXCEPTION 'Store not found.'
                            USING ERRCODE = 'P0002';
                    END IF;

                    BEGIN
                        v_approved_by := btrim(COALESCE(p_actor_oid, ''))::uuid;
                    EXCEPTION WHEN invalid_text_representation OR data_exception THEN
                        RAISE EXCEPTION 'Admin principal oid must be a GUID.'
                            USING ERRCODE = '22023';
                    END;
                    IF v_approved_by = '00000000-0000-0000-0000-000000000000'::uuid THEN
                        RAISE EXCEPTION 'Admin principal oid must be a GUID.'
                            USING ERRCODE = '22023';
                    END IF;

                    IF p_actor_tid IS NULL OR btrim(p_actor_tid) = '' THEN
                        RAISE EXCEPTION 'Admin principal tid is required.'
                            USING ERRCODE = '22023';
                    END IF;

                    v_approved_at := clock_timestamp();  -- timestamptz; do not AT TIME ZONE (that yields timestamp without tz)
                    v_expires_at := v_approved_at + interval '24 hours';
                    v_auth_id := gen_random_uuid();
                    v_audit_id := gen_random_uuid();
                    v_correlation := COALESCE(
                        NULLIF(p_correlation_id, '00000000-0000-0000-0000-000000000000'::uuid),
                        gen_random_uuid());
                    v_amr := NULLIF(btrim(COALESCE(p_amr_summary, '')), '');
                    v_acrs := NULLIF(btrim(COALESCE(p_acrs_summary, '')), '');

                    -- Security P3: ConsumedAt / RunId explicitly NULL at insert (no params for them).
                    INSERT INTO public."OperationalPurgeAuthorizations"
                        ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason", "ConsumedAt", "RunId")
                    VALUES
                        (v_auth_id, p_store_id, v_approved_by, v_approved_at, v_expires_at, v_reason, NULL, NULL);

                    v_after := jsonb_build_object(
                        'id', v_auth_id,
                        'storeId', p_store_id,
                        'approvedBy', v_approved_by,
                        'approvedAt', v_approved_at,
                        'expiresAt', v_expires_at);

                    INSERT INTO public."PlatformAudits"
                        ("Id", "AtUtc", "ActorOid", "ActorTid", "Action", "ResourceType", "ResourceId",
                         "AuthTime", "AmrSummary", "AcrsSummary", "Reason", "CorrelationId",
                         "BeforeJson", "AfterJson")
                    VALUES
                        (v_audit_id,
                         v_approved_at,
                         btrim(p_actor_oid),
                         btrim(p_actor_tid),
                         'retention.operational-purge.authorize',
                         'OperationalPurgeAuthorization',
                         v_auth_id::text,
                         p_auth_time,
                         v_amr,
                         v_acrs,
                         v_reason,
                         v_correlation,
                         NULL,
                         v_after);

                    "AuthorizationId" := v_auth_id;
                    "AuditId" := v_audit_id;
                    "ApprovedAt" := v_approved_at;
                    "ExpiresAt" := v_expires_at;
                    "ApprovedBy" := v_approved_by;
                    RETURN NEXT;
                END
                $fn$;
                """);

            migrationBuilder.Sql(
                """
                REVOKE ALL ON FUNCTION public.purge_authorization_mint(
                    uuid, text, text, text, bigint, text, text, uuid
                ) FROM PUBLIC;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT EXECUTE ON FUNCTION public.purge_authorization_mint(
                            uuid, text, text, text, bigint, text, text, uuid
                        ) TO arggon_app;
                    END IF;
                END $$;
                """);

            // Security P3: reject non-NULL ConsumedAt/RunId on INSERT (consume UPDATE still allowed).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."OperationalPurgeAuthorizations_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NEW."ConsumedAt" IS NOT NULL OR NEW."RunId" IS NOT NULL THEN
                            RAISE EXCEPTION 'OperationalPurgeAuthorizations: ConsumedAt and RunId must be NULL on insert'
                                USING ERRCODE = '22023';
                        END IF;
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: DELETE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD."ConsumedAt" IS NULL
                           AND NEW."ConsumedAt" IS NOT NULL
                           AND OLD."Id" = NEW."Id"
                           AND OLD."StoreId" = NEW."StoreId"
                           AND OLD."ApprovedBy" = NEW."ApprovedBy"
                           AND OLD."ApprovedAt" = NEW."ApprovedAt"
                           AND OLD."ExpiresAt" = NEW."ExpiresAt"
                           AND OLD."Reason" = NEW."Reason" THEN
                            RETURN NEW;
                        END IF;
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: only consume UPDATE is allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'OperationalPurgeAuthorizations: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE INSERT ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                        -- Re-assert consume-only UPDATE + no DELETE/TRUNCATE (idempotent).
                        GRANT SELECT ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        GRANT UPDATE ("ConsumedAt", "RunId") ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        REVOKE DELETE ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT INSERT ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        GRANT SELECT ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        GRANT UPDATE ("ConsumedAt", "RunId") ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        REVOKE DELETE ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS public.purge_authorization_mint(
                    uuid, text, text, text, bigint, text, text, uuid
                );
                """);

            // Restore pre-hardening INSERT guard (allow any INSERT).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."OperationalPurgeAuthorizations_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: DELETE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD."ConsumedAt" IS NULL
                           AND NEW."ConsumedAt" IS NOT NULL
                           AND OLD."Id" = NEW."Id"
                           AND OLD."StoreId" = NEW."StoreId"
                           AND OLD."ApprovedBy" = NEW."ApprovedBy"
                           AND OLD."ApprovedAt" = NEW."ApprovedAt"
                           AND OLD."ExpiresAt" = NEW."ExpiresAt"
                           AND OLD."Reason" = NEW."Reason" THEN
                            RETURN NEW;
                        END IF;
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: only consume UPDATE is allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'OperationalPurgeAuthorizations: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE public."OperationalPurgeAuthorizations"
                    DROP CONSTRAINT IF EXISTS "CK_OperationalPurgeAuthorizations_ExpiresAt_Exact24h";
                ALTER TABLE public."OperationalPurgeAuthorizations"
                    DROP CONSTRAINT IF EXISTS "CK_OperationalPurgeAuthorizations_ExpiresAt_Within24h";
                ALTER TABLE public."OperationalPurgeAuthorizations"
                    DROP CONSTRAINT IF EXISTS "CK_OperationalPurgeAuthorizations_Reason_MaxLen";
                """);
        }
    }
}
