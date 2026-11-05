using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// Security follow-up on attempt tables at #1181 merge <c>c49328a8</c> / Data L2+L4 from #1170:
    /// (1) BEFORE UPDATE + BEFORE TRUNCATE guards so attempts are append-only outside DEFINER purge;
    /// (2) purge DEFINER rejects <c>p_as_of</c> after ART today. Flags stay off.
    /// LegalHold is insert-only (Create takes legalHold). BEFORE UPDATE also blocks DEFINER
    /// callers, so a future post-insert hold needs a trigger exemption (or non-UPDATE design),
    /// not only a new DEFINER — see migrate-before-deploy. Must apply after #1196 ownership pin;
    /// CREATE OR REPLACE by a non-member of the mint owner is refused (fails safely). User
    /// triggers skip under session_replication_role=replica (bootstrap/tests only). Optional
    /// Token/Sign XML CHECK skipped — see PR body.
    /// </summary>
    public partial class HardenAttemptAppendOnlyAndAsOf1170 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                -- Append-only: block UPDATE (owner/migrator included). DELETE stays for DEFINER purge.
                CREATE OR REPLACE FUNCTION public.platform_subscription_attempt_block_update()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    RAISE EXCEPTION '% is append-only: UPDATE is not allowed', TG_TABLE_NAME
                        USING ERRCODE = '42501';
                END
                $fn$;

                CREATE OR REPLACE FUNCTION public.platform_subscription_attempt_block_truncate()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    RAISE EXCEPTION '% is append-only: TRUNCATE is not allowed', TG_TABLE_NAME
                        USING ERRCODE = '42501';
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_attempt_block_update() FROM PUBLIC;
                REVOKE ALL ON FUNCTION public.platform_subscription_attempt_block_truncate() FROM PUBLIC;

                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_attempts_block_update
                    ON public."PlatformSubscriptionInvoiceAttempts";
                CREATE TRIGGER trg_platform_subscription_invoice_attempts_block_update
                    BEFORE UPDATE ON public."PlatformSubscriptionInvoiceAttempts"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_attempt_block_update();

                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_attempts_block_truncate
                    ON public."PlatformSubscriptionInvoiceAttempts";
                CREATE TRIGGER trg_platform_subscription_invoice_attempts_block_truncate
                    BEFORE TRUNCATE ON public."PlatformSubscriptionInvoiceAttempts"
                    FOR EACH STATEMENT
                    EXECUTE FUNCTION public.platform_subscription_attempt_block_truncate();

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_attempts_block_update
                    ON public."PlatformSubscriptionCreditNoteAttempts";
                CREATE TRIGGER trg_platform_subscription_credit_note_attempts_block_update
                    BEFORE UPDATE ON public."PlatformSubscriptionCreditNoteAttempts"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_attempt_block_update();

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_attempts_block_truncate
                    ON public."PlatformSubscriptionCreditNoteAttempts";
                CREATE TRIGGER trg_platform_subscription_credit_note_attempts_block_truncate
                    BEFORE TRUNCATE ON public."PlatformSubscriptionCreditNoteAttempts"
                    FOR EACH STATEMENT
                    EXECUTE FUNCTION public.platform_subscription_attempt_block_truncate();
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_attempts_purge_expired(
                    p_store_id uuid,
                    p_as_of date,
                    p_limit int DEFAULT 5000
                )
                RETURNS bigint
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public, pg_temp
                AS $fn$
                DECLARE
                    v_deleted bigint;
                    v_art_today date;
                BEGIN
                    IF p_store_id IS NULL THEN
                        RAISE EXCEPTION 'p_store_id is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_as_of IS NULL THEN
                        RAISE EXCEPTION 'p_as_of is required' USING ERRCODE = '22004';
                    END IF;
                    v_art_today := ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date);
                    IF p_as_of > v_art_today THEN
                        RAISE EXCEPTION 'p_as_of must not be after ART today (%)', v_art_today
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_limit IS NULL OR p_limit < 1 OR p_limit > 50000 THEN
                        RAISE EXCEPTION 'p_limit out of range' USING ERRCODE = '22023';
                    END IF;

                    WITH doomed AS (
                        SELECT a."Id"
                          FROM public."PlatformSubscriptionInvoiceAttempts" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."PlatformSubscriptionInvoiceAttempts" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(
                    p_store_id uuid,
                    p_as_of date,
                    p_limit int DEFAULT 5000
                )
                RETURNS bigint
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public, pg_temp
                AS $fn$
                DECLARE
                    v_deleted bigint;
                    v_art_today date;
                BEGIN
                    IF p_store_id IS NULL THEN
                        RAISE EXCEPTION 'p_store_id is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_as_of IS NULL THEN
                        RAISE EXCEPTION 'p_as_of is required' USING ERRCODE = '22004';
                    END IF;
                    v_art_today := ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date);
                    IF p_as_of > v_art_today THEN
                        RAISE EXCEPTION 'p_as_of must not be after ART today (%)', v_art_today
                            USING ERRCODE = '22023';
                    END IF;
                    IF p_limit IS NULL OR p_limit < 1 OR p_limit > 50000 THEN
                        RAISE EXCEPTION 'p_limit out of range' USING ERRCODE = '22023';
                    END IF;

                    WITH doomed AS (
                        SELECT a."Id"
                          FROM public."PlatformSubscriptionCreditNoteAttempts" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."PlatformSubscriptionCreditNoteAttempts" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) FROM PUBLIC;
                REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) FROM PUBLIC;
                DO $revoke$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'REVOKE ALL ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) FROM arggon_app';
                        EXECUTE 'REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) FROM arggon_app';
                    END IF;
                END
                $revoke$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_attempts_block_truncate
                    ON public."PlatformSubscriptionCreditNoteAttempts";
                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_attempts_block_update
                    ON public."PlatformSubscriptionCreditNoteAttempts";
                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_attempts_block_truncate
                    ON public."PlatformSubscriptionInvoiceAttempts";
                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_attempts_block_update
                    ON public."PlatformSubscriptionInvoiceAttempts";
                DROP FUNCTION IF EXISTS public.platform_subscription_attempt_block_truncate();
                DROP FUNCTION IF EXISTS public.platform_subscription_attempt_block_update();
                """);

            // Restore prior purge bodies (no ART ceiling; search_path without pg_temp).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_attempts_purge_expired(
                    p_store_id uuid,
                    p_as_of date,
                    p_limit int DEFAULT 5000
                )
                RETURNS bigint
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_deleted bigint;
                BEGIN
                    IF p_store_id IS NULL THEN
                        RAISE EXCEPTION 'p_store_id is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_as_of IS NULL THEN
                        RAISE EXCEPTION 'p_as_of is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_limit IS NULL OR p_limit < 1 OR p_limit > 50000 THEN
                        RAISE EXCEPTION 'p_limit out of range' USING ERRCODE = '22023';
                    END IF;

                    WITH doomed AS (
                        SELECT a."Id"
                          FROM public."PlatformSubscriptionInvoiceAttempts" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."PlatformSubscriptionInvoiceAttempts" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(
                    p_store_id uuid,
                    p_as_of date,
                    p_limit int DEFAULT 5000
                )
                RETURNS bigint
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_deleted bigint;
                BEGIN
                    IF p_store_id IS NULL THEN
                        RAISE EXCEPTION 'p_store_id is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_as_of IS NULL THEN
                        RAISE EXCEPTION 'p_as_of is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_limit IS NULL OR p_limit < 1 OR p_limit > 50000 THEN
                        RAISE EXCEPTION 'p_limit out of range' USING ERRCODE = '22023';
                    END IF;

                    WITH doomed AS (
                        SELECT a."Id"
                          FROM public."PlatformSubscriptionCreditNoteAttempts" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."PlatformSubscriptionCreditNoteAttempts" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) FROM PUBLIC;
                REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) FROM PUBLIC;
                DO $revoke$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'REVOKE ALL ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) FROM arggon_app';
                        EXECUTE 'REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) FROM arggon_app';
                    END IF;
                END
                $revoke$;
                """);
        }
    }
}
