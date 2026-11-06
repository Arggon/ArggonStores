using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 follow-up / #1189 (Architect H8 on #1170): the SECURITY DEFINER attempt-table purge
    /// functions trusted <c>p_store_id</c> without binding it to the session tenant GUC. They now
    /// require the ambient transaction-local <c>app.store_id</c> (set explicitly by the caller in
    /// the same transaction — the OperationalPurgeRepository pattern, not RunAs itself) to be present
    /// and equal to <c>p_store_id</c>. This is mistake-proofing, NOT tenant authorization: any role
    /// granted EXECUTE can set the GUC itself, so EXECUTE must stay withheld until a store-bound
    /// authorization (mint token) exists. The hardened #1170 bodies (ART as-of ceiling, pg_temp in
    /// search_path) are preserved; EXECUTE stays withheld from arggon_app and flags stay off.
    /// Reversible Down restores the pre-guard bodies.
    /// </summary>
    public partial class AddStoreGucGuardToAttemptPurges1189 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(PurgeSql(
                "platform_subscription_invoice_attempts_purge_expired",
                "PlatformSubscriptionInvoiceAttempts",
                withStoreGuard: true));
            migrationBuilder.Sql(PurgeSql(
                "platform_subscription_credit_note_attempts_purge_expired",
                "PlatformSubscriptionCreditNoteAttempts",
                withStoreGuard: true));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(PurgeSql(
                "platform_subscription_invoice_attempts_purge_expired",
                "PlatformSubscriptionInvoiceAttempts",
                withStoreGuard: false));
            migrationBuilder.Sql(PurgeSql(
                "platform_subscription_credit_note_attempts_purge_expired",
                "PlatformSubscriptionCreditNoteAttempts",
                withStoreGuard: false));
        }

        private static string PurgeSql(string functionName, string table, bool withStoreGuard) => $$"""
                CREATE OR REPLACE FUNCTION public.{{functionName}}(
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
                    {{(withStoreGuard ? "v_ctx_text text;\n                    v_ctx_store uuid;" : string.Empty)}}
                BEGIN
                    IF p_store_id IS NULL THEN
                        RAISE EXCEPTION 'p_store_id is required' USING ERRCODE = '22004';
                    END IF;
                    {{(withStoreGuard ? GuardSql : string.Empty)}}IF p_as_of IS NULL THEN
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
                          FROM public."{{table}}" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."{{table}}" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.{{functionName}}(uuid, date, int) FROM PUBLIC;
                DO $revoke$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'REVOKE ALL ON FUNCTION public.{{functionName}}(uuid, date, int) FROM arggon_app';
                    END IF;
                END $revoke$;
                """;

        private const string GuardSql = """
                    -- #1189 H8: bind to the ambient RunAs store GUC (transaction-local app.store_id).
                    v_ctx_text := nullif(btrim(COALESCE(current_setting('app.store_id', true), '')), '');
                    IF v_ctx_text IS NULL THEN
                        RAISE EXCEPTION 'Store context is required.' USING ERRCODE = '22023';
                    END IF;
                    BEGIN
                        v_ctx_store := v_ctx_text::uuid;
                    EXCEPTION WHEN invalid_text_representation OR data_exception THEN
                        RAISE EXCEPTION 'Store context is required.' USING ERRCODE = '22023';
                    END;
                    IF v_ctx_store IS DISTINCT FROM p_store_id THEN
                        RAISE EXCEPTION 'Store context mismatch.' USING ERRCODE = '22023';
                    END IF;

""";
    }
}
