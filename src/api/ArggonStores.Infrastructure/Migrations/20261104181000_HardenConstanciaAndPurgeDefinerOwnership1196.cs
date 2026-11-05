using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1196 (Architect / Security P3 / QA LOW from #1181) + Security follow-up on attempt
    /// purge DEFINERs at c49328a8: pin SECURITY DEFINER ownership to the
    /// <c>purge_authorization_mint</c> owner with no table-owner fallback. Raise when that
    /// owner is missing or cannot act on the tables the functions touch (avoids 42501 at
    /// runtime). Same pin for constancia release/audit and attempts_purge_expired. Flags stay off.
    /// </summary>
    public partial class HardenConstanciaAndPurgeDefinerOwnership1196 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DO $owner$
                DECLARE
                    v_owner name;
                    v_owner_oid oid;
                    v_ok boolean;
                    v_mint regprocedure;
                BEGIN
                    -- Architect: require the mint DEFINER owner; never fall back to a table owner.
                    -- QA LOW: resolve by exact signature (not LIMIT 1) so decoy overloads cannot win.
                    v_mint := to_regprocedure(
                        'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)');
                    IF v_mint IS NULL OR NOT (SELECT prosecdef FROM pg_proc WHERE oid = v_mint) THEN
                        RAISE EXCEPTION
                            '#1196: purge_authorization_mint DEFINER owner is missing; refusing silent fallback'
                            USING ERRCODE = 'P0001';
                    END IF;
                    SELECT pg_get_userbyid(p.proowner), p.proowner
                      INTO v_owner, v_owner_oid
                    FROM pg_proc p
                    WHERE p.oid = v_mint;

                    -- QA MEDIUM: owner must own the table OR hold every privilege the body needs.
                    -- Constancia release reads LegalHold + inserts RetentionEvents.
                    IF to_regclass('public."SubscriptionConstancias"') IS NOT NULL THEN
                        SELECT (c.relowner = v_owner_oid)
                            OR (
                                has_table_privilege(v_owner, 'public."SubscriptionConstancias"', 'SELECT')
                                AND has_column_privilege(v_owner, 'public."SubscriptionConstancias"', 'LegalHold', 'UPDATE')
                                AND has_table_privilege(v_owner, 'public."SubscriptionConstanciaRetentionEvents"', 'INSERT')
                            )
                          INTO v_ok
                        FROM pg_class c
                        WHERE c.oid = 'public."SubscriptionConstancias"'::regclass;

                        IF NOT COALESCE(v_ok, false) THEN
                            RAISE EXCEPTION
                                '#1196: DEFINER owner % lacks rights on SubscriptionConstancias / RetentionEvents (would 42501 at runtime)',
                                v_owner
                                USING ERRCODE = '42501';
                        END IF;
                    END IF;

                    -- Attempt purge: SELECT (WHERE/CTE) + UPDATE (FOR UPDATE SKIP LOCKED) + DELETE.
                    IF to_regclass('public."PlatformSubscriptionInvoiceAttempts"') IS NOT NULL THEN
                        SELECT (c.relowner = v_owner_oid)
                            OR (
                                has_table_privilege(v_owner, 'public."PlatformSubscriptionInvoiceAttempts"', 'SELECT')
                                AND has_table_privilege(v_owner, 'public."PlatformSubscriptionInvoiceAttempts"', 'UPDATE')
                                AND has_table_privilege(v_owner, 'public."PlatformSubscriptionInvoiceAttempts"', 'DELETE')
                            )
                          INTO v_ok
                        FROM pg_class c
                        WHERE c.oid = 'public."PlatformSubscriptionInvoiceAttempts"'::regclass;

                        IF NOT COALESCE(v_ok, false) THEN
                            RAISE EXCEPTION
                                '#1196: DEFINER owner % lacks SELECT/UPDATE/DELETE on PlatformSubscriptionInvoiceAttempts (would 42501 at runtime)',
                                v_owner
                                USING ERRCODE = '42501';
                        END IF;
                    END IF;

                    IF to_regclass('public."PlatformSubscriptionCreditNoteAttempts"') IS NOT NULL THEN
                        SELECT (c.relowner = v_owner_oid)
                            OR (
                                has_table_privilege(v_owner, 'public."PlatformSubscriptionCreditNoteAttempts"', 'SELECT')
                                AND has_table_privilege(v_owner, 'public."PlatformSubscriptionCreditNoteAttempts"', 'UPDATE')
                                AND has_table_privilege(v_owner, 'public."PlatformSubscriptionCreditNoteAttempts"', 'DELETE')
                            )
                          INTO v_ok
                        FROM pg_class c
                        WHERE c.oid = 'public."PlatformSubscriptionCreditNoteAttempts"'::regclass;

                        IF NOT COALESCE(v_ok, false) THEN
                            RAISE EXCEPTION
                                '#1196: DEFINER owner % lacks SELECT/UPDATE/DELETE on PlatformSubscriptionCreditNoteAttempts (would 42501 at runtime)',
                                v_owner
                                USING ERRCODE = '42501';
                        END IF;
                    END IF;

                    IF to_regprocedure('public.subscription_constancia_retention_audit()') IS NOT NULL THEN
                        EXECUTE format(
                            'ALTER FUNCTION public.subscription_constancia_retention_audit() OWNER TO %I',
                            v_owner);
                    END IF;
                    IF to_regprocedure('public.subscription_constancia_release_legal_hold(uuid, text, uuid)') IS NOT NULL THEN
                        EXECUTE format(
                            'ALTER FUNCTION public.subscription_constancia_release_legal_hold(uuid, text, uuid) OWNER TO %I',
                            v_owner);
                    END IF;
                    IF to_regprocedure('public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int)') IS NOT NULL THEN
                        EXECUTE format(
                            'ALTER FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) OWNER TO %I',
                            v_owner);
                    END IF;
                    IF to_regprocedure('public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int)') IS NOT NULL THEN
                        EXECUTE format(
                            'ALTER FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) OWNER TO %I',
                            v_owner);
                    END IF;
                END
                $owner$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Ownership pin is idempotent hardening; Down is a no-op (cannot safely restore
            // the prior silent table-owner fallback without knowing the previous owner).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("-- #1196 Down: ownership pin retained (expand-only hardening).");
        }
    }
}
