-- #853 (#815 T0a, ADR-0008): read-only check that the API's DB role is not an owner.
-- Run it against each environment's database as any role that can read the catalogs, for
-- example: psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=<migrator role> -f scripts/db/check-app-role.sql
-- CI only: SELECT set_config('arggon.check_ci', '1', false); before the script (or
--   psql ... -c "SELECT set_config('arggon.check_ci','1',false)" -f ...).
-- Prod: run as a non-superuser (migrator / NOLOGIN owner member). Superuser sessions
-- without arggon.check_ci=1 raise immediately.
-- It checks the group role arggon_app and every role that is a member of it (the API
-- login). It raises (exit code 3 under psql ON_ERROR_STOP) when one of them:
--   * is a superuser, or has CREATEROLE, CREATEDB, REPLICATION or BYPASSRLS
--   * owns any table, view, sequence or function in the public schema, or the schema itself
--   * is a member of the role that owns any of those objects
--   * is a member of azure_pg_admin (Azure Flexible Server)
--   * has CREATE on schema public (PG <= 14 grants it to PUBLIC by default; migrations
--     REVOKE CREATE ON SCHEMA public FROM PUBLIC — this script also fails if PUBLIC retains CREATE)
--   * is a member, directly or inherited, of pg_read_all_data, pg_write_all_data,
--     pg_execute_server_program, pg_read_server_files or pg_write_server_files
-- Money-path drift (#1219 follow-up): SubscriptionCharges is column-scoped (RefundPending /
-- NcPending / UpdatedAt only) with money/identity frozen by trigger, refund attempts must be
-- inserted in the initial Pending state and derived from their charge, and the three guard
-- triggers (charge freeze, attempt insert guard, attempt freeze) must exist/enabled/bound.
-- It also fails when any SECURITY DEFINER function exists in schema public except the
-- allowlisted migrator-owned DEFINER helpers: purge_authorization_mint,
-- purge_state_mark_export_completed, purge_state_ensure_pending,
-- purge_state_transition, platform_subscription_invoice_mark_authorized,
-- platform_subscription_credit_note_mark_authorized,
-- platform_subscription_invoice_attempts_purge_expired /
-- platform_subscription_credit_note_attempts_purge_expired, and
-- subscription_constancia_release_legal_hold / subscription_constancia_retention_audit
-- (#745 B2; EXECUTE withheld from arggon_app until Legal enables release) (pinned
-- search_path=pg_catalog, public[, pg_temp]; EXECUTE revoked from PUBLIC; owner must be
-- NOLOGIN except bootstrap superusers and the R-D2 migrator exception below). Superuser DEFINER owners always fail unless
-- arggon.check_ci=1 (Testcontainers / CI). Running this script as a superuser without
-- that GUC fails loudly — prod must use a non-superuser. mark_authorized helpers: EXECUTE to
-- arggon_app only. attempts_purge_expired / constancia release: EXECUTE deliberately
-- withheld from arggon_app until Gonzalo/Legal enable them (flags stay off). Raw INSERT on
-- OperationalPurgeAuthorizations is denied for the app role. StoreOperationalPurgeStates
-- is SELECT-only for the app (no INSERT/UPDATE; episode/status/export writes via DEFINER).
-- #974: invoice/NC CAE/QR column UPDATE revoked; authorize via DEFINER.
-- Authorized freeze includes consult columns. Unknown freeze allows consult/LegalHold/UpdatedAt
-- (+ Auth/Reject transition fields). Identity FKs/Ids omitted from app UPDATE grants.
-- Consult columns LastConsultedAt/LastConsultResponseXml positively asserted as UPDATEable.
-- #974 M1: PlatformSubscriptionInvoiceAttempts is append-only (SELECT/INSERT; no UPDATE/DELETE/TRUNCATE).
-- Grants (Reviewer M1): it also fails when
-- arggon_app or a member has TRUNCATE, REFERENCES or
-- TRIGGER on any public table (so GRANT ALL is caught), UPDATE/DELETE on the append-only
-- OrderAttentionHistory / MerchantAgreementAcceptances / FiscalArchive* / StoreLegalHoldEvents / PlatformFiscalIssuers (INSERT/UPDATE/DELETE/TRUNCATE) / PlatformSubscriptionInvoices|CreditNotes|InvoiceAttempts (DELETE/TRUNCATE; fiscal-archive / purge exclusion) (and DELETE on StoreOperationalPurgeStates), or anything beyond SELECT on __EFMigrationsHistory; and when the
-- migrator's default privileges for arggon_app on tables and sequences in public are
-- missing, or give tables more than SELECT and INSERT.
-- It changes nothing. It prints only role and object names, never data or credentials.
--
-- PG16+ implicit ADMIN membership (release plan R-D1 / G-1, Security's narrow rule):
-- when a non-superuser migrator runs CREATE ROLE arggon_app (AddAppDbRole), PostgreSQL 16+
-- grants the creator an ADMIN-only membership (admin_option=t, inherit_option=f,
-- set_option=f). Through it the migrator gains no privileges of arggon_app (no inherit,
-- no SET ROLE); it may only GRANT/REVOKE arggon_app. This script accepts EXACTLY ONE such
-- membership and ONLY when its member is the role named with -v migrator=<role>:
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -f scripts/db/check-app-role.sql
-- That member is then not walked as an app role. Everything else still FAILs: any other
-- direct member with admin_option=t, an admin member with inherit_option or set_option
-- true, a second admin member, or an admin member while -v migrator is missing/empty.
-- Members without admin_option (the API login) are always walked and checked as app roles.
-- The exemption is gated on server_version_num >= 160000 (PG16+), not 15: inherit_option and
-- set_option exist only on PG16+. On PG < 16 those columns are absent, the block never runs, and
-- every member is walked (fail closed; prod is PG16).
-- Strict DEFINER EXECUTE (follow-up to #1286): only arggon_app and the function owner may
-- EXECUTE a SECURITY DEFINER function in public (superusers aside). Any other role FAILs with
-- the function, the role and the path (direct proacl entry, PUBLIC, the inheriting membership
-- chain, or a SET ROLE membership chain). -v app_member_execute=<role> accepts only that role's
-- DIRECT inheriting membership in arggon_app (and prints a NOTICE naming it). Prod does not set
-- it before PR-B; PR-B's release sets it to the API login's exact name under Security's gate.
-- -v admin_set_role=<role> accepts ONLY owner-only SET ROLE paths: admin -> owner, or
-- admin -> <-v migrator> -> owner (the R-D2 / #1196 mint-owner edge), every hop SET-only, the
-- owner not a superuser, and no superuser / arggon_app / azure_pg_admin / app-member / api-like
-- role on the path (see set_paths0). The NOTICE lists only accepted paths, or says nothing was
-- accepted. It FAILs if that role equals app_member_execute, is a superuser, owns a DEFINER
-- (other than as -v migrator), or can EXECUTE one without SET ROLE. Clone re-baseline:
-- rehearsaladmin. Prod: the ops admin identity from #1291 step 3, never the API login.
-- -v api_login=<role> (GUC arggon.check_api_login; DevOps sets it on prod to the API login's exact
-- name before #1291 step 3 O5) FAILs if admin_set_role equals it, if it is on any otherwise
-- accepted admin path, or if app_member_execute is set and differs from it. NOTICE names it.
-- Empty: no extra check (the has-EXECUTE-without-SET heuristic still applies).
-- Option B (#1291; Gonzalo accepted 2026-11-10 09:45 ART): a named, EXPIRING exception for exactly
-- three lines on the 10 R-D2 helpers: L1 c_optb_api_login via INHERIT in azure_pg_admin, L2
-- c_optb_db_scripts_login via the same path, L3 azure_pg_admin's platform-implicit path. Both
-- names are hard-coded (DECLARE); -v api_login / -v db_scripts_login are optional cross-checks
-- that FAIL if they differ. The release kit copies these constants from its pinned copy of this file (gen.sh).
-- Live only while c_dayc_expiry (DECLARE, starts NULL) is set and not passed, and M57 is recorded.
-- The step 3 PR removes all three constants (and L1/L2 with them); it never bumps the date.
--
-- R-D2 / G-2 temporary SECURITY DEFINER owner exception (Security, release plan §9 b-prime, §15):
-- every SECURITY DEFINER function in public whose owner can LOGIN fails (M3 below), except
-- while the owner is EXACTLY the -v migrator role (non-superuser) and the function is one of
-- these 10, matched by p.oid::regprocedure text (schema, name and identity argument types,
-- rendered with search_path=pg_catalog) against this fixed list:
--   public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)
--   public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)
--   public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)
--   public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)
--   public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)
--   public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone)
--   public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid)
--   public.purge_state_transition(uuid,text,text,text,uuid)
--   public.subscription_constancia_release_legal_hold(uuid,text,uuid)
--   public.subscription_constancia_retention_audit()
-- Each exempted function prints a NOTICE. Every other DEFINER rule (allowlist, pinned
-- search_path, no PUBLIC EXECUTE, arggon_app EXECUTE / long-purge flags, superuser P3) still
-- applies to these 10. No -v migrator (or empty), another owner, another signature or an 11th
-- DEFINER is never exempt. Temporary until the NOLOGIN owner D3 release (Security-gated)
-- does ALTER FUNCTION ... OWNER; that release deletes this exception.
-- Non-psql callers (Npgsql tests) set the GUC directly instead:
--   SELECT set_config('arggon.check_migrator', '<role>', false);
--   SELECT set_config('arggon.check_app_member_execute', '<role>', false);  -- optional, see above
--   SELECT set_config('arggon.check_admin_set_role', '<role>', false);      -- optional, see above
--   SELECT set_config('arggon.check_api_login', '<role>', false);           -- optional, see above
-- psql-preamble:begin (psql only; Npgsql callers strip this block and set the GUC themselves)
\set ON_ERROR_STOP on
\if :{?migrator}
SELECT set_config('arggon.check_migrator', :'migrator', false) AS check_app_role_migrator \gset
\else
SELECT set_config('arggon.check_migrator', '', false) AS check_app_role_migrator \gset
\endif
\if :{?app_member_execute}
SELECT set_config('arggon.check_app_member_execute', :'app_member_execute', false) AS check_app_role_app_member_execute \gset
\else
SELECT set_config('arggon.check_app_member_execute', '', false) AS check_app_role_app_member_execute \gset
\endif
\if :{?api_login}
SELECT set_config('arggon.check_api_login', :'api_login', false) AS check_app_role_api_login \gset
\else
SELECT set_config('arggon.check_api_login', '', false) AS check_app_role_api_login \gset
\endif
\if :{?db_scripts_login}
SELECT set_config('arggon.check_db_scripts_login', :'db_scripts_login', false) AS check_app_role_db_scripts_login \gset
\else
SELECT set_config('arggon.check_db_scripts_login', '', false) AS check_app_role_db_scripts_login \gset
\endif
\if :{?admin_set_role}
SELECT set_config('arggon.check_admin_set_role', :'admin_set_role', false) AS check_app_role_admin_set_role \gset
\else
SELECT set_config('arggon.check_admin_set_role', '', false) AS check_app_role_admin_set_role \gset
\endif
-- psql-preamble:end
DO $$
-- Initializers and the superuser guard run before the search_path pin (Reviewer L1 at d825113c):
-- builtins are pg_catalog-qualified; coalesce is SQL grammar, not a function, so it can't be shadowed.
DECLARE
    problems text[] := ARRAY[]::pg_catalog.text[];
    r record;
    v_ci text := coalesce(pg_catalog.current_setting('arggon.check_ci', true), '');
    v_migrator text := coalesce(pg_catalog.current_setting('arggon.check_migrator', true), '');
    v_app_oid oid;
    v_exempt oid;  -- the migrator's accepted ADMIN-only membership (PG16+), else NULL
    v_app_member text := coalesce(pg_catalog.current_setting('arggon.check_app_member_execute', true), '');
    v_admin text := coalesce(pg_catalog.current_setting('arggon.check_admin_set_role', true), '');
    v_admin_matched text[];
    v_api text := coalesce(pg_catalog.current_setting('arggon.check_api_login', true), '');
    v_api_blocked text[];
    -- Option B expiry (#1291; Gonzalo 2026-11-10 09:45 ART). Starts NULL (inert). Set to Day C +
    -- 14 days by a ONE-LINE commit once Day C is scheduled; Security gates that commit. The step 3
    -- PR removes all three constants (and L1/L2); it never bumps the date. Never extend without a new acceptance.
    c_dayc_expiry CONSTANT date := DATE '2026-11-26';
    -- Option B L1/L2 role names (H1, Reviewer at 2163030a): hard-coded, changed only with the expiry
    -- in a Security-gated commit. Role names, not secrets. The step 3 cleanup PR REMOVES these and
    -- c_dayc_expiry. L2's name is the role observed on the B-0 clone (rh-b0b r4/r6).
    c_optb_api_login CONSTANT name := 'api_identity-zte5gyclyjcfe';
    c_optb_db_scripts_login CONSTANT name := 'db_scripts_identity-zte5gyclyjcfe';
    v_api_eff text;
    v_db_scripts text := coalesce(pg_catalog.current_setting('arggon.check_db_scripts_login', true), '');
    v_test_mode boolean;
    v_expiry date;
    v_today date;
    v_m57 boolean;
    v_optb boolean;
    v_optb_problems text[];
    v_optb_lines text[];
    v_optb_line text;
    v_edge text;
    v_set_edge text;
    v_exec_search_path text;
    v_exec_problems text[];
    v_app_member_direct boolean;
    v_script_search_path text;
    -- R-D2 (see header): the only DEFINERs a LOGIN migrator may own, until the NOLOGIN owner D3.
    -- Also the option B helper list (h10 in the strict block): one list for both exceptions.
    v_rd2_helpers constant text[] := ARRAY[
        'public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)',
        'public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)',
        'public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)',
        'public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)',
        'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)',
        'public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone)',
        'public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid)',
        'public.purge_state_transition(uuid,text,text,text,uuid)',
        'public.subscription_constancia_release_legal_hold(uuid,text,uuid)',
        'public.subscription_constancia_retention_audit()'
    ];
    v_rd2_exempt int := 0;
    v_search_path text;
BEGIN
    -- Pin search_path for the whole check (Reviewer L2 on d887fc4d): every catalog name below must
    -- resolve to pg_catalog, never to a shadowing object in public. The script names public objects
    -- schema-qualified. Transaction-local; restored before the pass NOTICEs. The strict block's
    -- (and #1286's M3) own save/pin/restore run sequentially inside it, each restoring this value.
    v_script_search_path := pg_catalog.current_setting('search_path');
    PERFORM pg_catalog.set_config('search_path', 'pg_catalog, pg_temp', true);
    -- TESTS-ONLY overrides (option B) are honored only in test mode: arggon.check_ci=1 AND a
    -- superuser session, which the guard below refuses outside CI and which Azure prod never has.
    v_test_mode := v_ci = '1' AND current_setting('is_superuser') = 'on';
    -- #1196 QA LOW / Security: do not silently skip DEFINER-superuser checks as a
    -- bootstrap superuser. Prod must run as non-superuser; CI sets arggon.check_ci=1.
    IF pg_catalog.current_setting('is_superuser') OPERATOR(pg_catalog.=) 'on' AND v_ci OPERATOR(pg_catalog.<>) '1' THEN
        RAISE EXCEPTION
            'app role check failed: refuse to run as superuser outside CI (set arggon.check_ci=1 for Testcontainers, or use a non-superuser migrator session)';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
        RAISE EXCEPTION 'app role check failed: role arggon_app does not exist';
    END IF;

    SELECT oid INTO v_app_oid FROM pg_roles WHERE rolname = 'arggon_app';

    -- R-D1 / G-1: classify direct ADMIN memberships of arggon_app (see header).
    IF current_setting('server_version_num')::int >= 160000 THEN
        problems := problems || ARRAY(
            SELECT CASE
                       WHEN m.inherit_option OR m.set_option THEN
                           format('%I is an ADMIN member of arggon_app with inherit_option=%s, set_option=%s (only admin-only is accepted)',
                                  pg_get_userbyid(m.member), m.inherit_option, m.set_option)
                       WHEN v_migrator = '' THEN
                           format('%I is an ADMIN-only member of arggon_app but -v migrator is missing or empty', pg_get_userbyid(m.member))
                       WHEN pg_get_userbyid(m.member) <> v_migrator THEN
                           format('%I is an ADMIN-only member of arggon_app but is not the migrator (%I)', pg_get_userbyid(m.member), v_migrator)
                       ELSE NULL
                   END
            FROM pg_auth_members m
            WHERE m.roleid = v_app_oid AND m.admin_option
        );
        problems := array_remove(problems, NULL);

        IF (SELECT count(*) FROM pg_auth_members m WHERE m.roleid = v_app_oid AND m.admin_option) > 1 THEN
            problems := problems || format('arggon_app has %s ADMIN members (exactly one, the migrator, is accepted): %s',
                (SELECT count(*) FROM pg_auth_members m WHERE m.roleid = v_app_oid AND m.admin_option),
                (SELECT string_agg(quote_ident(pg_get_userbyid(m.member)), ', ' ORDER BY pg_get_userbyid(m.member))
                   FROM pg_auth_members m WHERE m.roleid = v_app_oid AND m.admin_option));
        ELSIF v_migrator <> '' THEN
            SELECT m.member INTO v_exempt
            FROM pg_auth_members m
            WHERE m.roleid = v_app_oid AND m.admin_option
              AND NOT m.inherit_option AND NOT m.set_option
              AND pg_get_userbyid(m.member) = v_migrator
              -- PG16 allows one row per grantor: any other inherit/set row of the migrator
              -- voids the exemption, so the migrator is then walked (and fails) as an app role.
              AND NOT EXISTS (SELECT 1 FROM pg_auth_members x
                              WHERE x.roleid = v_app_oid AND x.member = m.member
                                AND (x.inherit_option OR x.set_option));
        END IF;
    END IF;

    FOR r IN
        WITH RECURSIVE app_roles(oid) AS (
            SELECT oid FROM pg_roles WHERE rolname = 'arggon_app'
            UNION
            SELECT m.member FROM pg_auth_members m JOIN app_roles a ON m.roleid = a.oid
            -- the single accepted ADMIN-only migrator membership is not an app role (R-D1)
            WHERE NOT (m.roleid = v_app_oid AND m.member IS NOT DISTINCT FROM v_exempt)
        )
        SELECT ro.oid, ro.rolname, ro.rolsuper, ro.rolcreaterole, ro.rolcreatedb, ro.rolreplication, ro.rolbypassrls
        FROM pg_roles ro JOIN app_roles a ON a.oid = ro.oid
    LOOP
        IF r.rolsuper OR r.rolcreaterole OR r.rolcreatedb OR r.rolreplication OR r.rolbypassrls THEN
            problems := problems || format('%I has an elevated attribute (superuser/createrole/createdb/replication/bypassrls)', r.rolname);
        END IF;

        problems := problems || ARRAY(
            SELECT format('%I owns or is a member of the owner (%I) of %s %I', r.rolname, pg_get_userbyid(o.owner), o.kind, o.name)
            FROM (
                SELECT c.relowner AS owner, c.relname::text AS name, 'relation' AS kind
                FROM pg_class c
                WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
                UNION ALL
                SELECT p.proowner, p.proname::text, 'function'
                FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace
                UNION ALL
                SELECT n.nspowner, n.nspname::text, 'schema'
                FROM pg_namespace n WHERE n.nspname = 'public'
            ) o
            WHERE o.owner = r.oid OR pg_has_role(r.oid, o.owner, 'MEMBER')
        );

        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'azure_pg_admin')
           AND pg_has_role(r.oid, 'azure_pg_admin', 'MEMBER') THEN
            problems := problems || format('%I is a member of azure_pg_admin', r.rolname);
        END IF;

        IF has_schema_privilege(r.oid, 'public', 'CREATE') THEN
            problems := problems || format('%I has CREATE on schema public', r.rolname);
        END IF;

        problems := problems || ARRAY(
            SELECT format('%I is a member of %I', r.rolname, p.rolname)
            FROM pg_roles p
            WHERE p.rolname IN ('pg_read_all_data', 'pg_write_all_data', 'pg_execute_server_program',
                                'pg_read_server_files', 'pg_write_server_files')
              AND pg_has_role(r.oid, p.oid, 'MEMBER')
        );

        problems := problems || ARRAY(
            SELECT format('%I has %s on %s', r.rolname, priv, c.relname)
            FROM pg_class c
            CROSS JOIN unnest(ARRAY['TRUNCATE', 'REFERENCES', 'TRIGGER']) AS priv
            WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p')
              AND has_table_privilege(r.oid, c.oid, priv)
        );

        problems := problems || ARRAY(
            SELECT format('%I has %s on append-only %s', r.rolname, x.priv, x.rel)
            FROM (VALUES ('OrderAttentionHistory', 'UPDATE'), ('OrderAttentionHistory', 'DELETE'),
                  ('StoreSubscriptionEvents', 'UPDATE'), ('StoreSubscriptionEvents', 'DELETE'),
                         ('SubscriptionCancellationRequests', 'UPDATE'), ('SubscriptionCancellationRequests', 'DELETE'),
                         ('SubscriptionCancellationRequests', 'TRUNCATE'),
                         ('SubscriptionChargeRefundAttempts', 'DELETE'),
                         ('SubscriptionChargeRefundAttempts', 'TRUNCATE'),
                         ('SubscriptionConstancias', 'DELETE'),
                         ('SubscriptionConstancias', 'TRUNCATE'),
                         ('SubscriptionConstanciaDeliveries', 'UPDATE'), ('SubscriptionConstanciaDeliveries', 'DELETE'),
                         ('SubscriptionConstanciaDeliveries', 'TRUNCATE'),
                         ('EmailSendRecords', 'UPDATE'),
                         ('EmailSendRecords', 'DELETE'),
                         ('EmailSendRecords', 'TRUNCATE'),
                         ('SubscriptionConstanciaRetentionEvents', 'UPDATE'),
                         ('SubscriptionConstanciaRetentionEvents', 'DELETE'),
                         ('SubscriptionConstanciaRetentionEvents', 'TRUNCATE'),
                         ('MerchantAgreementAcceptances', 'UPDATE'), ('MerchantAgreementAcceptances', 'DELETE'),
                         ('MerchantAgreementDocuments', 'UPDATE'), ('MerchantAgreementDocuments', 'DELETE'),
                         ('FiscalArchiveBillingCharges', 'UPDATE'), ('FiscalArchiveBillingCharges', 'DELETE'),
                         ('FiscalArchiveBillingEvents', 'UPDATE'), ('FiscalArchiveBillingEvents', 'DELETE'),
                         ('FiscalArchiveMpPayments', 'UPDATE'), ('FiscalArchiveMpPayments', 'DELETE'),
                         ('StoreLegalHoldEvents', 'UPDATE'), ('StoreLegalHoldEvents', 'DELETE'),
                         ('OperationalPurgeStepAudits', 'UPDATE'), ('OperationalPurgeStepAudits', 'DELETE'),
                         ('PlatformAudits', 'UPDATE'), ('PlatformAudits', 'DELETE'),
                         ('PlatformSubscriptionInvoiceAttempts', 'UPDATE'), ('PlatformSubscriptionInvoiceAttempts', 'DELETE'),
                         ('PlatformSubscriptionCreditNoteAttempts', 'UPDATE'), ('PlatformSubscriptionCreditNoteAttempts', 'DELETE'),
                         ('PlatformFiscalIssuers', 'INSERT'), ('PlatformFiscalIssuers', 'UPDATE'), ('PlatformFiscalIssuers', 'DELETE'),
                         ('PlatformFiscalIssuers', 'TRUNCATE'),
                         ('PlatformSubscriptionInvoices', 'DELETE'),
                         ('PlatformSubscriptionInvoices', 'TRUNCATE'),
                         ('PlatformSubscriptionCreditNotes', 'DELETE'),
                         ('PlatformSubscriptionCreditNotes', 'TRUNCATE'),
                         ('PlatformSubscriptionInvoiceAttempts', 'TRUNCATE'),
                         ('PlatformSubscriptionCreditNoteAttempts', 'TRUNCATE'),
                         ('MonotributoTripwireAudits', 'UPDATE'), ('MonotributoTripwireAudits', 'DELETE'),
                         ('MonotributoTripwireAudits', 'TRUNCATE'),
                         ('OperationalPurgeAuthorizations', 'INSERT'),
                         ('OperationalPurgeAuthorizations', 'DELETE'),
                         ('StoreOperationalPurgeStates', 'DELETE'),
                         ('__EFMigrationsHistory', 'INSERT'), ('__EFMigrationsHistory', 'UPDATE'),
                         ('__EFMigrationsHistory', 'DELETE')) AS x(rel, priv)
            WHERE to_regclass(format('public.%I', x.rel)) IS NOT NULL
              AND has_table_privilege(r.oid, to_regclass(format('public.%I', x.rel)), x.priv)
        );
    END LOOP;


    -- #1005b / Architect M2 / Data L1 / Reviewer L-n2: EmailSendRecords column-scoped UPDATE only.
    -- has_table_privilege UPDATE is false for column-only grants; also deny identity columns.
    -- (Do not alias pg_roles as r — that collides with the FOR r loop variable above.)
    problems := problems || ARRAY(
        SELECT format('%I has table-level UPDATE on EmailSendRecords', 'arggon_app')
        WHERE to_regclass('public."EmailSendRecords"') IS NOT NULL
          AND has_table_privilege('arggon_app', 'public."EmailSendRecords"', 'UPDATE')
    );
    problems := problems || ARRAY(
        SELECT format('arggon_app has UPDATE on EmailSendRecords.%s (must be denied)', x.col)
        FROM (VALUES ('Id'), ('StoreId'), ('IdempotencyKey'), ('MaskedTo'), ('MessageType'), ('CreatedAt')) AS x(col)
        WHERE to_regclass('public."EmailSendRecords"') IS NOT NULL
          AND has_column_privilege('arggon_app', 'public."EmailSendRecords"', x.col, 'UPDATE')
    );
    problems := problems || ARRAY(
        SELECT format('arggon_app missing UPDATE on EmailSendRecords.%s', x.col)
        FROM (VALUES ('Status'), ('ProviderMessageId'), ('ErrorCode'), ('UpdatedAt')) AS x(col)
        WHERE to_regclass('public."EmailSendRecords"') IS NOT NULL
          AND NOT has_column_privilege('arggon_app', 'public."EmailSendRecords"', x.col, 'UPDATE')
    );
    -- #1219 (Security P2, money path): SubscriptionChargeRefundAttempts column-scoped UPDATE only.
    -- has_table_privilege UPDATE is false for column-only grants; also deny identity/money columns.
    problems := problems || ARRAY(
        SELECT format('%I has table-level UPDATE on SubscriptionChargeRefundAttempts', 'arggon_app')
        WHERE to_regclass('public."SubscriptionChargeRefundAttempts"') IS NOT NULL
          AND has_table_privilege('arggon_app', 'public."SubscriptionChargeRefundAttempts"', 'UPDATE')
    );
    problems := problems || ARRAY(
        SELECT format('arggon_app has UPDATE on SubscriptionChargeRefundAttempts.%s (must be denied)', x.col)
        FROM (VALUES ('Id'), ('StoreId'), ('SubscriptionChargeId'), ('CancellationRequestId'),
                     ('ProviderPaymentId'), ('IdempotencyKey'), ('AmountArs'), ('CreatedAt')) AS x(col)
        WHERE to_regclass('public."SubscriptionChargeRefundAttempts"') IS NOT NULL
          AND has_column_privilege('arggon_app', 'public."SubscriptionChargeRefundAttempts"', x.col, 'UPDATE')
    );
    problems := problems || ARRAY(
        SELECT format('arggon_app missing UPDATE on SubscriptionChargeRefundAttempts.%s', x.col)
        FROM (VALUES ('Status'), ('MpRefundId'), ('ErrorCode'), ('UpdatedAt'),
                     ('RequestedAt'), ('SettledAt'), ('FailureCount')) AS x(col)
        WHERE to_regclass('public."SubscriptionChargeRefundAttempts"') IS NOT NULL
          AND NOT has_column_privilege('arggon_app', 'public."SubscriptionChargeRefundAttempts"', x.col, 'UPDATE')
    );

    -- #1219 follow-up / #1231 Security-Data gate: SubscriptionCharges is the money-path ledger.
    -- App may only UPDATE RefundPending / NcPending / UpdatedAt; every other column is denied
    -- (fail-closed: a future money/identity column granted UPDATE fails the drift gate).
    problems := problems || ARRAY(
        SELECT format('%I has table-level UPDATE on SubscriptionCharges', 'arggon_app')
        WHERE to_regclass('public."SubscriptionCharges"') IS NOT NULL
          AND has_table_privilege('arggon_app', 'public."SubscriptionCharges"', 'UPDATE')
    );
    problems := problems || ARRAY(
        SELECT format('arggon_app has UPDATE on SubscriptionCharges.%s (must be denied)', c.column_name)
        FROM information_schema.columns c
        WHERE c.table_schema = 'public' AND c.table_name = 'SubscriptionCharges'
          AND c.column_name NOT IN ('RefundPending', 'NcPending', 'UpdatedAt')
          AND has_column_privilege('arggon_app', format('public.%I', c.table_name), c.column_name, 'UPDATE')
    );
    problems := problems || ARRAY(
        SELECT format('arggon_app missing UPDATE on SubscriptionCharges.%s', x.col)
        FROM (VALUES ('RefundPending'), ('NcPending'), ('UpdatedAt')) AS x(col)
        WHERE to_regclass('public."SubscriptionCharges"') IS NOT NULL
          AND NOT has_column_privilege('arggon_app', 'public."SubscriptionCharges"', x.col, 'UPDATE')
    );
    -- Refund attempts: fail-closed too — any UPDATE outside the state-machine allowlist fails.
    problems := problems || ARRAY(
        SELECT format('arggon_app has UPDATE on SubscriptionChargeRefundAttempts.%s (must be denied)', c.column_name)
        FROM information_schema.columns c
        WHERE c.table_schema = 'public' AND c.table_name = 'SubscriptionChargeRefundAttempts'
          AND c.column_name NOT IN ('Status', 'MpRefundId', 'ErrorCode', 'UpdatedAt',
                                    'RequestedAt', 'SettledAt', 'FailureCount')
          AND has_column_privilege('arggon_app', format('public.%I', c.table_name), c.column_name, 'UPDATE')
    );
    -- Money-path guard triggers must exist, be enabled, and be bound to the right function/event
    -- (BEFORE=2, INSERT=4, UPDATE=16, ROW=1; drift gate for the freeze/insert guards).
    problems := problems || ARRAY(
        SELECT format('trigger %s on %s is missing, disabled, or mis-bound', x.trg, x.rel)
        FROM (VALUES
                  ('trg_subscription_charge_freeze_columns', 'SubscriptionCharges',
                   'platform_subscription_charge_freeze_columns', 19),
                  ('trg_subscription_charge_refund_attempt_guard_insert', 'SubscriptionChargeRefundAttempts',
                   'platform_subscription_charge_refund_attempt_guard_insert', 7),
                  ('trg_subscription_charge_refund_attempts_freeze_columns', 'SubscriptionChargeRefundAttempts',
                   'platform_subscription_charge_refund_attempt_freeze_columns', 19)
             ) AS x(trg, rel, proc, bits)
        WHERE to_regclass(format('public.%I', x.rel)) IS NOT NULL
          AND NOT EXISTS (
              SELECT 1 FROM pg_trigger t
              JOIN pg_class c ON c.oid = t.tgrelid
              JOIN pg_proc p ON p.oid = t.tgfoid
              WHERE t.tgname = x.trg AND c.relname = x.rel AND t.tgenabled = 'O'
                AND p.proname = x.proc
                AND (t.tgtype::int & x.bits) = x.bits
          )
    );

    -- Deliveries: no table-level UPDATE; deny every column UPDATE.
    problems := problems || ARRAY(
        SELECT format('arggon_app has UPDATE on SubscriptionConstanciaDeliveries.%s', c.column_name)
        FROM information_schema.columns c
        WHERE c.table_schema = 'public'
          AND c.table_name = 'SubscriptionConstanciaDeliveries'
          AND has_column_privilege('arggon_app', format('public.%I', c.table_name), c.column_name, 'UPDATE')
    );

    -- Default privileges: the migrator (owner of __EFMigrationsHistory) must grant arggon_app
    -- on future tables and sequences in public, and tables must get SELECT and INSERT only.
    problems := problems || ARRAY(
        SELECT format('default privileges for arggon_app on %s in public (for role %I) are missing',
                      CASE t.objtype WHEN 'r' THEN 'tables' ELSE 'sequences' END,
                      coalesce(pg_get_userbyid(mig.owner), '?'))
        FROM (VALUES ('r'::"char"), ('S'::"char")) AS t(objtype)
        CROSS JOIN (SELECT (SELECT relowner FROM pg_class WHERE oid = to_regclass('public."__EFMigrationsHistory"')) AS owner) mig
        WHERE NOT EXISTS (
            SELECT 1
            FROM pg_default_acl d, aclexplode(d.defaclacl) a
            WHERE d.defaclnamespace = 'public'::regnamespace
              AND d.defaclobjtype = t.objtype
              AND (mig.owner IS NULL OR d.defaclrole = mig.owner)
              AND a.grantee = 'arggon_app'::regrole
        )
    );

    problems := problems || ARRAY(
        SELECT DISTINCT format('default privileges give arggon_app %s on new tables (for role %I)', a.privilege_type, pg_get_userbyid(d.defaclrole))
        FROM pg_default_acl d, aclexplode(d.defaclacl) a
        WHERE d.defaclobjtype = 'r'
          AND a.grantee = 'arggon_app'::regrole
          AND a.privilege_type NOT IN ('SELECT', 'INSERT')
    );

    -- Allowlist: only purge_authorization_mint and purge_state_mark_export_completed may be
    -- SECURITY DEFINER, with pinned search_path and EXECUTE revoked from PUBLIC / granted to arggon_app.
    problems := problems || ARRAY(
        SELECT format('SECURITY DEFINER function public.%I (owner %I)', p.proname, pg_get_userbyid(p.proowner))
        FROM pg_proc p
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND p.proname NOT IN (
              'purge_authorization_mint',
              'purge_state_mark_export_completed',
              'purge_state_ensure_pending',
              'purge_state_transition',
              'platform_subscription_invoice_mark_authorized',
              'platform_subscription_credit_note_mark_authorized',
              'platform_subscription_invoice_attempts_purge_expired',
              'platform_subscription_credit_note_attempts_purge_expired',
              'subscription_constancia_release_legal_hold',
              'subscription_constancia_retention_audit'
          )
    );

    problems := problems || ARRAY(
        SELECT format('SECURITY DEFINER helper public.%I missing pinned search_path=pg_catalog, public[, pg_temp]', p.proname)
        FROM pg_proc p
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND p.proname IN (
              'purge_authorization_mint',
              'purge_state_mark_export_completed',
              'purge_state_ensure_pending',
              'purge_state_transition',
              'platform_subscription_invoice_mark_authorized',
              'platform_subscription_credit_note_mark_authorized',
              'platform_subscription_invoice_attempts_purge_expired',
              'platform_subscription_credit_note_attempts_purge_expired',
              'subscription_constancia_release_legal_hold',
              'subscription_constancia_retention_audit'
          )
          AND NOT (
              p.proconfig IS NOT NULL
              AND EXISTS (
                  SELECT 1
                  FROM unnest(p.proconfig) cfg
                  WHERE cfg IN (
                      'search_path=pg_catalog, public',
                      'search_path=pg_catalog,public',
                      'search_path=pg_catalog, public, pg_temp',
                      'search_path=pg_catalog,public,pg_temp'
                  )
              )
          )
    );

    problems := problems || ARRAY(
        SELECT format('SECURITY DEFINER helper public.%I is executable by PUBLIC', p.proname)
        FROM pg_proc p
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND p.proname IN (
              'purge_authorization_mint',
              'purge_state_mark_export_completed',
              'purge_state_ensure_pending',
              'purge_state_transition',
              'platform_subscription_invoice_mark_authorized',
              'platform_subscription_credit_note_mark_authorized',
              'platform_subscription_invoice_attempts_purge_expired',
              'platform_subscription_credit_note_attempts_purge_expired',
              'subscription_constancia_release_legal_hold',
              'subscription_constancia_retention_audit'
          )
          AND has_function_privilege('public', p.oid, 'EXECUTE')
    );

    problems := problems || ARRAY(
        SELECT format('SECURITY DEFINER helper public.%I is not executable by arggon_app', p.proname)
        FROM pg_proc p
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND p.proname IN (
              'purge_authorization_mint',
              'purge_state_mark_export_completed',
              'purge_state_ensure_pending',
              'purge_state_transition',
              'platform_subscription_invoice_mark_authorized',
              'platform_subscription_credit_note_mark_authorized'
          )
          AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app')
          AND NOT has_function_privilege('arggon_app', p.oid, 'EXECUTE')
    );

    -- #974 M5: attempts long-purge DEFINER exists but flags stay off — arggon_app must not EXECUTE.
    problems := problems || ARRAY(
        SELECT format('SECURITY DEFINER helper public.%I must not be executable by arggon_app (long-purge flags off)', p.proname)
        FROM pg_proc p
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND p.proname IN ('platform_subscription_invoice_attempts_purge_expired',
              'platform_subscription_credit_note_attempts_purge_expired',
              'subscription_constancia_release_legal_hold',
              'subscription_constancia_retention_audit')
          AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app')
          AND has_function_privilege('arggon_app', p.oid, 'EXECUTE')
    );

    -- Strict DEFINER EXECUTE (release plan §3 item 7; follow-up to #1286; Security 2026-11-10).
    -- The B-0 prod-like clone showed the API login with EXECUTE on all 10 DEFINER helpers while
    -- the lab showed none. Only arggon_app and the function owner may EXECUTE a SECURITY DEFINER
    -- function in public. Every other role that can run one FAILs, and the message names the
    -- function (regprocedure), the role and every PATH that lets it:
    --   * "direct proacl entry"                       the role itself is a grantee in proacl
    --   * "PUBLIC proacl entry"                       reported once per function as role PUBLIC
    --   * "membership a -> b -> c (function owner)"   an inheriting pg_auth_members chain to the owner
    --   * "membership a -> b (proacl entry for b)"    an inheriting chain to a grantee (incl. arggon_app)
    --   * "SET ROLE membership a -> b (...)"          a chain of set_option=t memberships into a role
    --     that can EXECUTE it (owner, arggon_app, a grantee, or one inheriting from those): SET ROLE
    --     b, then EXECUTE works even when has_function_privilege(a, ...) is false (inherit=f).
    -- Excluded: superusers (they bypass ACLs, so nothing can be revoked from them; in CI the
    -- bootstrap superuser owns the helpers under arggon.check_ci=1), the owner and arggon_app.
    -- Built-in pg_* roles are NOT excluded: GRANT EXECUTE ... TO pg_monitor (etc.) is possible.
    -- Inherit chains follow only edges that pass privileges (PG16+: inherit_option; PG < 16: the
    -- member's rolinherit), plus the implicit database-owner -> pg_database_owner edge. SET chains
    -- follow set_option=t edges (PG < 16: every edge). The a' ADMIN-only migrator membership in
    -- arggon_app (admin=t, inherit=f, set=f) is neither, so it is never flagged here.
    -- -v app_member_execute=<role> (GUC arggon.check_app_member_execute) accepts exactly ONE
    -- path shape for exactly that role: the DIRECT edge <role> -> arggon_app (inherit_option=t;
    -- its SET ROLE twin on the same direct edge too). Nested chains, any other role and any other
    -- path of that role still FAIL. Empty or unset accepts nothing. Prod does NOT set it before
    -- PR-B; PR-B's release sets it to the API login's exact name under Security's gate.
    -- -v admin_set_role=<role> (GUC arggon.check_admin_set_role) accepts ONLY owner-only SET ROLE
    -- paths: admin -> owner, or admin -> <-v migrator> -> owner, every hop SET-only (set=t,
    -- inherit=f), the owner not a superuser, and no superuser / arggon_app / azure_pg_admin /
    -- app member / api-like role on the path (see set_paths0). SET into a superuser, arggon_app,
    -- a grantee or anything else still FAILs with the normal message. Empty or unset accepts none; there is
    -- no blanket exemption (azure_pg_admin members included). It FAILs when it equals
    -- app_member_execute, is a superuser, owns a DEFINER (other than as the -v migrator, R-D2),
    -- or can EXECUTE any DEFINER without SET ROLE (inherit chain, direct/PUBLIC grant, or a
    -- platform-implicit privilege: has_function_privilege is true). A NOTICE names it and lists
    -- the matched paths, or says nothing matched. Clone re-baseline: rehearsaladmin. Prod: the
    -- dedicated ops admin identity from #1291 step 3, never the API login.
    -- The long-purge rule above (arggon_app must not EXECUTE while the flags are off) is unchanged.
    -- Pin search_path for this block (Reviewer L2): catalog names and regprocedure text must not
    -- depend on the caller's search_path or on shadowing objects in public (output is
    -- schema-qualified: public.fn(args)). Restored right after; schema-qualified set_config.
    -- Option B gate (#1291, Gonzalo 2026-11-10 09:45 ART). The exception is live ONLY when
    -- c_dayc_expiry is set, today (ART) <= c_dayc_expiry, and M57 is recorded. NULL expiry =
    -- inert: every line FAILs as before. Tests-only (v_test_mode):
    -- arggon.check_test_dayc_expiry replaces the constant ('none' = NULL), arggon.check_test_today
    -- replaces today.
    -- An EXPIRED exception, or one without M57 recorded, is inert: nothing is accepted, so every
    -- azure_pg_admin line FAILs exactly as with a NULL expiry, and the reason is added to those
    -- FAILs. It is not a FAIL on its own, so a database with no azure_pg_admin path (CI, dev) is not
    -- failed by the calendar or by a missing M57 row. The accepted set is never wider.
    v_expiry := CASE WHEN v_test_mode AND coalesce(current_setting('arggon.check_test_dayc_expiry', true), '') <> ''
                     THEN CASE WHEN current_setting('arggon.check_test_dayc_expiry', true) = 'none' THEN NULL
                               ELSE current_setting('arggon.check_test_dayc_expiry', true)::date END
                     ELSE c_dayc_expiry END;
    v_today := CASE WHEN v_test_mode AND coalesce(current_setting('arggon.check_test_today', true), '') <> ''
                    THEN current_setting('arggon.check_test_today', true)::date
                    ELSE (now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date END;
    v_optb := false;
    v_optb_problems := ARRAY[]::text[];
    IF v_expiry IS NULL THEN
        RAISE NOTICE 'strict DEFINER EXECUTE: option B exception inert (c_dayc_expiry is NULL); azure_pg_admin lines FAIL';
    ELSIF v_today > v_expiry THEN
        v_optb_problems := v_optb_problems || format('option B exception EXPIRED: today %s is after c_dayc_expiry %s (Day C + 14 days); a new acceptance from Gonzalo is required', v_today, v_expiry);
        RAISE WARNING 'strict DEFINER EXECUTE: option B exception EXPIRED (today % > c_dayc_expiry %); inert, azure_pg_admin lines FAIL', v_today, v_expiry;
    ELSE
        -- A session that can't read the history (not the migrator) sees M57 as absent: inert, never wider.
        IF pg_catalog.to_regclass('public."__EFMigrationsHistory"') IS NOT NULL
           AND pg_catalog.has_table_privilege(pg_catalog.to_regclass('public."__EFMigrationsHistory"'), 'SELECT') THEN
            EXECUTE 'SELECT EXISTS (SELECT 1 FROM public."__EFMigrationsHistory" WHERE "MigrationId" = $1)'
                USING '20261110140000_RevokeNonAppDefinerExecute1291' INTO v_m57;
        END IF;
        IF NOT coalesce(v_m57, false) THEN
            v_optb_problems := v_optb_problems || 'option B exception requires migration 20261110140000_RevokeNonAppDefinerExecute1291 (M57) in __EFMigrationsHistory; it is absent'::text;
            RAISE WARNING 'strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL';
        ELSE
            v_optb := true;
            RAISE NOTICE 'strict DEFINER EXECUTE: option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291); expires at step 3 completion or Day C + 14 days, whichever is first (c_dayc_expiry %)', v_expiry;
        END IF;
    END IF;
    -- The api login for the guards: the -v value, else the hard-coded L1 name (an unset -v never
    -- widens anything). The app-member equality guard below still uses only the -v value.
    v_api_eff := CASE WHEN v_api <> '' THEN v_api ELSE c_optb_api_login END;
    v_exec_search_path := pg_catalog.current_setting('search_path');
    PERFORM pg_catalog.set_config('search_path', 'pg_catalog, pg_temp', true);
    v_edge := CASE WHEN current_setting('server_version_num')::int >= 160000
                   THEN 'm.inherit_option' ELSE 'mr.rolinherit' END;
    v_set_edge := CASE WHEN current_setting('server_version_num')::int >= 160000
                       THEN 'm.set_option' ELSE 'true' END;
    EXECUTE format($exec$
        WITH RECURSIVE
        defs AS (
            SELECT p.oid, p.oid::regprocedure::text AS fn, p.proowner,
                   coalesce(p.proacl, acldefault('f', p.proowner)) AS acl
            FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace AND p.prosecdef
        ),
        acl AS (
            SELECT d.oid, a.grantee
            FROM defs d CROSS JOIN LATERAL aclexplode(d.acl) a
            WHERE a.privilege_type = 'EXECUTE'
        ),
        edges AS (
            SELECT m.member, m.roleid
            FROM pg_auth_members m JOIN pg_roles mr ON mr.oid = m.member
            WHERE %1$s
            UNION
            SELECT db.datdba, dbo.oid
            FROM pg_database db JOIN pg_roles dbo ON dbo.rolname = 'pg_database_owner'
            WHERE db.datname = current_database()
        ),
        set_edges AS (
            SELECT DISTINCT m.member, m.roleid
            FROM pg_auth_members m
            WHERE %2$s
        ),
        chain AS (
            SELECT r.oid AS start_role, r.oid AS cur, ARRAY[r.oid] AS path
            FROM pg_roles r WHERE NOT r.rolsuper
            UNION ALL
            SELECT c.start_role, e.roleid, c.path || e.roleid
            FROM chain c JOIN edges e ON e.member = c.cur
            WHERE e.roleid <> ALL (c.path)
        ),
        set_chain AS (
            SELECT r.oid AS start_role, r.oid AS cur, ARRAY[r.oid] AS path
            FROM pg_roles r WHERE NOT r.rolsuper
            UNION ALL
            SELECT c.start_role, e.roleid, c.path || e.roleid
            FROM set_chain c JOIN set_edges e ON e.member = c.cur
            WHERE e.roleid <> ALL (c.path)
        ),
        -- Option B (#1291): azure_pg_admin's platform-implicit EXECUTE. sim_exec is EMPTY outside
        -- the tests-only simulation (%%11$s = false): vanilla PG cannot grant EXECUTE without an ACL
        -- entry or a membership, so the Testcontainers tests switch it on to model Azure, where
        -- azure_pg_admin and every role inheriting it pass has_function_privilege with neither.
        reach_az AS (
            SELECT DISTINCT ch.start_role AS role_oid
            FROM chain ch JOIN pg_roles a ON a.oid = ch.cur AND a.rolname = 'azure_pg_admin'
        ),
        sim_exec AS (
            SELECT role_oid FROM reach_az WHERE %11$s
        ),
        cand AS (
            SELECT d.oid, d.fn, d.proowner, r.oid AS role_oid, r.rolname
            FROM defs d CROSS JOIN pg_roles r
            WHERE NOT r.rolsuper
              AND r.oid <> d.proowner
              AND r.rolname <> 'arggon_app'
              AND (has_function_privilege(r.oid, d.oid, 'EXECUTE') OR r.oid IN (SELECT role_oid FROM sim_exec))
        ),
        hops AS (
            SELECT x.path, string_agg(quote_ident(pr.rolname), ' -> ' ORDER BY u.ord) AS txt
            FROM (SELECT DISTINCT path FROM chain UNION SELECT DISTINCT path FROM set_chain) x
            CROSS JOIN LATERAL unnest(x.path) WITH ORDINALITY AS u(roid, ord)
            JOIN pg_roles pr ON pr.oid = u.roid
            GROUP BY x.path
        ),
        paths AS (
            SELECT c.oid, c.role_oid,
                   CASE
                       WHEN cardinality(ch.path) = 1 THEN 'direct proacl entry'
                       ELSE 'membership ' || h.txt
                            || CASE WHEN ch.cur = c.proowner THEN ' (function owner)'
                                    ELSE format(' (proacl entry for %%I)', pg_get_userbyid(ch.cur)) END
                   END AS how, ch.path, 'inherit'::text AS kind,
                   (cardinality(ch.path) = 2 AND ch.cur <> c.proowner
                    AND pg_get_userbyid(ch.cur) = 'arggon_app'
                    AND %3$L <> '' AND c.rolname = %3$L) AS accepted
            FROM cand c
            JOIN chain ch ON ch.start_role = c.role_oid
            JOIN hops h ON h.path = ch.path
            WHERE ch.cur = c.proowner
               OR EXISTS (SELECT 1 FROM acl x WHERE x.oid = c.oid AND x.grantee = ch.cur)
        ),
        set_paths0 AS (
            -- SET ROLE <target>, then EXECUTE: the target can run it (or is a superuser).
            SELECT d.oid, d.fn, r.oid AS role_oid, r.rolname, sc.path,
                   'SET ROLE membership ' || h.txt
                   || CASE WHEN t.oid = d.proowner THEN ' (function owner)'
                           WHEN t.rolname = 'arggon_app' THEN ' (arggon_app can EXECUTE)'
                           WHEN t.rolsuper THEN ' (superuser)'
                           ELSE format(' (%%I can EXECUTE)', t.rolname) END AS how,
                   (cardinality(sc.path) = 2 AND t.rolname = 'arggon_app'
                    AND %3$L <> '' AND r.rolname = %3$L
                    AND EXISTS (SELECT 1 FROM edges e WHERE e.member = r.oid AND e.roleid = t.oid))
                   OR adm.ok AS accepted,
                   adm.ok AS admin_ok,
                   adm.api_blocked
            FROM defs d
            JOIN set_chain sc ON cardinality(sc.path) > 1
            JOIN pg_roles r ON r.oid = sc.start_role
            JOIN pg_roles t ON t.oid = sc.cur
            -- Owner-only admin exception (Security spec at d825113c), -v admin_set_role:
            --  (1) the FINAL target is the function owner, and the owner is not a superuser;
            --  (2) shape: admin -> owner, or admin -> <-v migrator> -> owner (the migrator's existing
            --      R-D2 / #1196 mint-owner edge). At most 3 roles; no other intermediate;
            --  (3) EVERY hop is SET-only (set_option=t, inherit_option=f; PG < 16 cannot express it,
            --      so nothing is accepted there), including the migrator -> owner hop;
            --  (4) no role on the path is a superuser, arggon_app, azure_pg_admin, the
            --      app_member_execute role, or "the api login". Before PR-B the script has no
            --      api-login variable, so "the api login" means any path role other than the owner
            --      and the admin that can EXECUTE some DEFINER it doesn't own WITHOUT SET ROLE
            --      (has_function_privilege): that is exactly the clone's api_exec=t shape.
            --  (5) -v api_login=<role> (%7$L): a path with that role on it is never accepted, and is
            --      reported on its own (api_blocked). The heuristic in (4) still applies.
            CROSS JOIN LATERAL (SELECT (
                   %4$L <> '' AND r.rolname = %4$L AND %4$L IS DISTINCT FROM %3$L
                   AND t.oid = d.proowner AND NOT t.rolsuper
                   AND (cardinality(sc.path) = 2
                        OR (cardinality(sc.path) = 3 AND %5$L <> '' AND pg_get_userbyid(sc.path[2]) = %5$L))
                   AND NOT EXISTS (
                       SELECT 1 FROM generate_subscripts(sc.path, 1) AS gi(i)
                       WHERE gi.i < cardinality(sc.path)
                         -- PG16 keeps one row per grantor: the hop is SET-only only if SOME row on
                         -- the pair has set_option=t and NO row has inherit_option=t.
                         AND NOT (EXISTS (SELECT 1 FROM pg_auth_members m
                                          WHERE m.member = sc.path[gi.i] AND m.roleid = sc.path[gi.i + 1] AND %6$s)
                                  AND NOT EXISTS (SELECT 1 FROM pg_auth_members m
                                                  WHERE m.member = sc.path[gi.i] AND m.roleid = sc.path[gi.i + 1] AND %8$s)))
                   AND NOT EXISTS (
                       SELECT 1 FROM unnest(sc.path) AS hp(roid) JOIN pg_roles hr ON hr.oid = hp.roid
                       WHERE hr.rolsuper
                          OR hr.rolname IN ('arggon_app', 'azure_pg_admin')
                          OR (%3$L <> '' AND hr.rolname = %3$L)
                          OR (hr.oid <> d.proowner AND hr.rolname <> %4$L
                              AND EXISTS (SELECT 1 FROM defs d2
                                          WHERE d2.proowner <> hr.oid
                                            AND has_function_privilege(hr.oid, d2.oid, 'EXECUTE'))))
                   ) AS base_ok,
                   (%7$L <> '' AND EXISTS (SELECT 1 FROM unnest(sc.path) AS ap2(roid)
                                           WHERE pg_get_userbyid(ap2.roid) = %7$L)) AS api_on) adm0
            CROSS JOIN LATERAL (SELECT adm0.base_ok AND NOT adm0.api_on AS ok,
                                       adm0.base_ok AND adm0.api_on AS api_blocked) adm
            JOIN hops h ON h.path = sc.path
            WHERE r.oid <> d.proowner
              AND r.rolname <> 'arggon_app'
              AND (t.rolsuper OR has_function_privilege(t.oid, d.oid, 'EXECUTE') OR t.oid IN (SELECT role_oid FROM sim_exec))
        ),
        set_paths AS (
            -- The migrator's own migrator -> owner hop is accepted ONLY as the tail of an accepted
            -- admin -> migrator -> owner path for the same function (the R-D2 / #1196 mint-owner
            -- edge, already checked SET-only there). On its own it still FAILs.
            SELECT s.oid, s.fn, s.role_oid, s.rolname, s.how, s.path, s.accepted OR s.mig_ok AS accepted, s.admin_ok, s.mig_ok, s.api_blocked
            FROM (SELECT s0.*,
                         EXISTS (SELECT 1 FROM set_paths0 a
                                 WHERE a.admin_ok AND a.oid = s0.oid AND cardinality(a.path) = 3
                                   AND a.path[2:3] = s0.path) AS mig_ok
                  FROM set_paths0 s0) s
        ),
        roles_fn AS (
            SELECT oid, fn, role_oid, rolname FROM cand
            UNION
            SELECT oid, fn, role_oid, rolname FROM set_paths
        ),
        all_paths AS (
            SELECT oid, role_oid, how, path, kind, accepted FROM paths
            UNION ALL
            SELECT oid, role_oid, how, path, 'set'::text, accepted FROM set_paths
        ),
        -- Option B (Gonzalo 2026-11-10 09:45 ART, #1291 comment 6767687564): EXACTLY three named,
        -- expiring lines, only on the 10 R-D2 helpers (signature-exact), only while %%9$L is true
        -- (c_dayc_expiry set and not passed, and M57 recorded). Each is role + path, never a wildcard:
        --   L3 azure_pg_admin: no ACL entry (nor PUBLIC) on the helper, no pg_auth_members edge to
        --      the owner or arggon_app, no path the check can resolve, and pg_has_role USAGE into
        --      BOTH the owner and arggon_app (platform-implicit; tests-only simulation: %%11$s);
        --   L1 c_optb_api_login / L2 c_optb_db_scripts_login (hard-coded): a direct INHERIT
        --      membership in azure_pg_admin, no ACL entry, L3 holding on that helper, and no path
        --      other than the SET ROLE twin of that same membership (role -> azure_pg_admin).
        -- Any other role (e.g. rehearsaladmin via azure_pg_admin), helper or path still FAILs.
        -- L4 (unified after #1286 merged): the 10 helpers come from v_rd2_helpers (%%14$L), the same
        -- signature-exact list R-D2's M3 owner exception uses, so the two cannot drift.
        h10 AS (
            SELECT pg_catalog.to_regprocedure(x) AS oid
            FROM unnest(%14$L::text[]) AS x
        ),
        az AS (SELECT oid FROM pg_roles WHERE rolname = 'azure_pg_admin'),
        l3 AS (
            SELECT d.oid, d.fn, az.oid AS az_oid
            FROM defs d CROSS JOIN az
            WHERE %9$L::boolean
              AND d.oid IN (SELECT oid FROM h10 WHERE oid IS NOT NULL)
              AND (has_function_privilege(az.oid, d.oid, 'EXECUTE') OR az.oid IN (SELECT role_oid FROM sim_exec))
              AND NOT EXISTS (SELECT 1 FROM acl x WHERE x.oid = d.oid AND x.grantee IN (az.oid, 0))
              AND NOT EXISTS (SELECT 1 FROM pg_auth_members m
                              WHERE m.member = az.oid
                                AND m.roleid IN (d.proowner, (SELECT oid FROM pg_roles WHERE rolname = 'arggon_app')))
              AND NOT EXISTS (SELECT 1 FROM all_paths p WHERE p.oid = d.oid AND p.role_oid = az.oid)
              AND ((pg_has_role(az.oid, d.proowner, 'USAGE')
                    AND pg_has_role(az.oid, (SELECT oid FROM pg_roles WHERE rolname = 'arggon_app'), 'USAGE'))
                   OR %11$s)
        ),
        optb AS (
            SELECT l3.oid, l3.fn, l3.az_oid AS role_oid, 'L3'::text AS line, 'azure_pg_admin'::name AS rolname,
                   'platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app)'::text AS how
            FROM l3
            UNION ALL
            SELECT l3.oid, l3.fn, r.oid, CASE WHEN r.rolname = %12$L THEN 'L1' ELSE 'L2' END, r.rolname,
                   format('INHERIT membership %%I -> azure_pg_admin', r.rolname)
            -- H1: L1/L2 match ONLY the hard-coded c_optb_api_login / c_optb_db_scripts_login (%%12$L,
            -- %%13$L); a -v value never names the exemption (a mismatching -v FAILs, below).
            FROM l3 JOIN pg_roles r ON r.rolname IN (%12$L, %13$L)
            WHERE NOT r.rolsuper AND r.oid <> l3.az_oid
              AND EXISTS (SELECT 1 FROM edges e WHERE e.member = r.oid AND e.roleid = l3.az_oid)
              AND NOT EXISTS (SELECT 1 FROM acl x WHERE x.oid = l3.oid AND x.grantee = r.oid)
              AND NOT EXISTS (SELECT 1 FROM all_paths p
                              WHERE p.oid = l3.oid AND p.role_oid = r.oid
                                AND NOT (p.kind = 'set' AND p.path = ARRAY[r.oid, l3.az_oid]))
        ),
        verdict AS (
            SELECT f.fn, f.rolname,
                   string_agg(p.how, ' | ' ORDER BY p.how COLLATE "C") FILTER (WHERE NOT p.accepted) AS bad,
                   bool_or(p.accepted) AS any_accepted,
                   EXISTS (SELECT 1 FROM acl x WHERE x.oid = f.oid AND x.grantee = 0) AS via_public,
                   EXISTS (SELECT 1 FROM cand c WHERE c.oid = f.oid AND c.role_oid = f.role_oid) AS has_priv,
                   EXISTS (SELECT 1 FROM optb o WHERE o.oid = f.oid AND o.role_oid = f.role_oid) AS optb_ok
            FROM roles_fn f LEFT JOIN all_paths p ON p.oid = f.oid AND p.role_oid = f.role_oid
            GROUP BY f.oid, f.fn, f.role_oid, f.rolname
        )
        SELECT (SELECT coalesce(array_agg(msg ORDER BY msg COLLATE "C"), ARRAY[]::text[]) FROM (
            SELECT format('SECURITY DEFINER %%s is executable by %%I via %%s (only arggon_app and the owner may EXECUTE)',
                          v.fn, v.rolname, v.bad) AS msg
            FROM verdict v WHERE v.bad IS NOT NULL AND NOT v.optb_ok
            UNION ALL
            SELECT format('SECURITY DEFINER %%s is executable by %%I via an unresolved path (only arggon_app and the owner may EXECUTE)',
                          v.fn, v.rolname)
            FROM verdict v WHERE v.bad IS NULL AND v.has_priv AND NOT coalesce(v.any_accepted, false) AND NOT v.via_public AND NOT v.optb_ok
            UNION ALL
            SELECT format('SECURITY DEFINER %%s is executable by PUBLIC via PUBLIC proacl entry (only arggon_app and the owner may EXECUTE)', d.fn)
            FROM defs d WHERE EXISTS (SELECT 1 FROM acl x WHERE x.oid = d.oid AND x.grantee = 0)
        ) s),
               (SELECT coalesce(array_agg(m ORDER BY m COLLATE "C"), ARRAY[]::text[])
                FROM (SELECT DISTINCT format('%%s via %%s%%s', sp.fn, sp.how, CASE WHEN sp.mig_ok THEN ' [R-D2 migrator hop of the admin path]' ELSE '' END) AS m
                      FROM set_paths sp WHERE sp.admin_ok OR sp.mig_ok) am),
               (SELECT coalesce(array_agg(m ORDER BY m COLLATE "C"), ARRAY[]::text[])
                FROM (SELECT DISTINCT format('SECURITY DEFINER %%s: api login %%I (-v api_login, else c_optb_api_login) is on the admin SET ROLE path %%s; never accepted', sp.fn, %7$L, sp.how) AS m
                      FROM set_paths sp WHERE sp.api_blocked) ab),
               (SELECT coalesce(array_agg(m ORDER BY m COLLATE "C"), ARRAY[]::text[])
                FROM (SELECT format('option B %%s accepted: %%I on %%s via %%s', o.line, o.rolname, o.fn, o.how) AS m FROM optb o) ob)
    $exec$, v_edge, v_set_edge, v_app_member, v_admin, v_migrator,
       CASE WHEN current_setting('server_version_num')::int >= 160000 THEN 'm.set_option' ELSE 'false' END,
       v_api_eff,
       CASE WHEN current_setting('server_version_num')::int >= 160000 THEN 'm.inherit_option' ELSE 'true' END,
       v_optb, v_db_scripts, CASE WHEN v_test_mode AND pg_catalog.current_setting('arggon.check_test_platform_implicit', true) = 'on' THEN 'true' ELSE 'false' END,
       c_optb_api_login, c_optb_db_scripts_login, v_rd2_helpers)
        INTO v_exec_problems, v_admin_matched, v_api_blocked, v_optb_lines;
    -- The EXPIRED / M57-absent reason rides on the strict FAILs only (see the option B gate).
    IF pg_catalog.cardinality(v_exec_problems) > 0 THEN
        v_exec_problems := v_exec_problems || v_optb_problems;
    END IF;
    FOREACH v_optb_line IN ARRAY v_optb_lines LOOP
        RAISE NOTICE 'strict DEFINER EXECUTE: % (expires c_dayc_expiry %)', v_optb_line, v_expiry;
    END LOOP;
    -- H1: a -v api_login / -v db_scripts_login that differs from the hard-coded names FAILs.
    IF v_api <> '' AND v_api <> c_optb_api_login THEN
        v_exec_problems := v_exec_problems || format('-v api_login=%I differs from c_optb_api_login=%I (option B L1 is hard-coded; change both in a Security-gated commit)', v_api, c_optb_api_login);
    END IF;
    IF v_db_scripts <> '' AND v_db_scripts <> c_optb_db_scripts_login THEN
        v_exec_problems := v_exec_problems || format('-v db_scripts_login=%I differs from c_optb_db_scripts_login=%I (option B L2 is hard-coded; change both in a Security-gated commit)', v_db_scripts, c_optb_db_scripts_login);
    END IF;
    IF v_admin <> '' AND v_admin = v_api_eff THEN
        v_exec_problems := v_exec_problems || format('-v admin_set_role=%I equals the api login (-v api_login, else c_optb_api_login): the admin SET ROLE exception must never be the API login', v_admin);
    END IF;
    -- Only with an explicit -v api_login: before PR-B, CI and tests name other app members.
    IF v_api <> '' AND v_app_member <> '' AND v_app_member <> v_api THEN
        v_exec_problems := v_exec_problems || format('-v app_member_execute=%I differs from -v api_login=%I: PR-B names the API login as the only accepted app member', v_app_member, v_api);
    END IF;
    v_exec_problems := v_exec_problems || v_api_blocked;
    IF v_api <> '' THEN
        RAISE NOTICE 'strict DEFINER EXECUTE: api login % (-v api_login): never accepted as or on an admin SET ROLE path', quote_ident(v_api);
    END IF;
    IF v_admin <> '' THEN
        IF v_admin = v_app_member THEN
            v_exec_problems := v_exec_problems || format('-v admin_set_role=%I equals -v app_member_execute: the admin SET ROLE exception must never be the app/API login', v_admin);
        END IF;
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_admin AND rolsuper) THEN
            v_exec_problems := v_exec_problems || format('-v admin_set_role=%I is a superuser (a non-SET path: superusers bypass EXECUTE ACLs)', v_admin);
        END IF;
        v_exec_problems := v_exec_problems || ARRAY(
            SELECT q.msg FROM (SELECT CASE WHEN ap.proowner = ar.oid
                        THEN format('SECURITY DEFINER %s is owned by -v admin_set_role=%I (only the -v migrator''s R-D2 ownership is accepted)', ap.oid::regprocedure, v_admin)
                        ELSE format('SECURITY DEFINER %s is executable by -v admin_set_role=%I without SET ROLE (non-SET path: inherit membership, direct or PUBLIC grant, or a platform-implicit privilege); only SET ROLE paths are accepted for it', ap.oid::regprocedure, v_admin) END AS msg
            FROM pg_proc ap JOIN pg_roles ar ON ar.rolname = v_admin
            WHERE ap.pronamespace = 'public'::regnamespace AND ap.prosecdef AND NOT ar.rolsuper
              AND ((ap.proowner = ar.oid AND v_admin IS DISTINCT FROM v_migrator)
                   OR (ap.proowner <> ar.oid AND has_function_privilege(ar.oid, ap.oid, 'EXECUTE')))) q
            ORDER BY q.msg COLLATE "C");
        IF cardinality(v_admin_matched) > 0 THEN
            RAISE NOTICE 'strict DEFINER EXECUTE: admin SET ROLE exception % accepted % SET ROLE path(s) (owner-only, SET-only; -v admin_set_role): %', quote_ident(v_admin), cardinality(v_admin_matched), array_to_string(v_admin_matched, '; ');
        ELSE
            RAISE NOTICE 'strict DEFINER EXECUTE: -v admin_set_role=% matched no owner-only SET ROLE path; nothing accepted', quote_ident(v_admin);
        END IF;
    END IF;
    IF v_app_member <> '' THEN
        -- Version-aware (Reviewer L1): v_edge is m.inherit_option on PG16+, mr.rolinherit on PG < 16;
        -- static SQL naming inherit_option would fail to parse on PG15.
        EXECUTE format('SELECT EXISTS (SELECT 1 FROM pg_auth_members m JOIN pg_roles mr ON mr.oid = m.member
                        WHERE mr.rolname = $1 AND m.roleid = (SELECT oid FROM pg_roles WHERE rolname = %L) AND %s)',
                       'arggon_app', v_edge)
            USING v_app_member INTO v_app_member_direct;
        IF v_app_member_direct THEN
            RAISE NOTICE 'strict DEFINER EXECUTE: accepted app member % (direct inheriting membership in arggon_app only; -v app_member_execute, set by PR-B under Security''s gate)', quote_ident(v_app_member);
        ELSE
            RAISE NOTICE 'strict DEFINER EXECUTE: -v app_member_execute=% is not a direct inheriting member of arggon_app; nothing accepted', quote_ident(v_app_member);
        END IF;
    END IF;
    PERFORM pg_catalog.set_config('search_path', v_exec_search_path, true);
    problems := problems || v_exec_problems;

    -- M3: DEFINER owner must be NOLOGIN (prod object-owner). Applies to EVERY SECURITY DEFINER
    -- function in public, not only the allowlisted names. Bootstrap superusers are left to the
    -- P3 rule below (fail outside CI). R-D2 (see header): a LOGIN owner is accepted only when it
    -- is exactly the -v migrator role and the function's regprocedure is one of the fixed 10.
    -- regprocedure text depends on search_path, so pin it to pg_catalog, pg_temp (schema-qualified
    -- output; pg_temp last so a same-session temp pg_roles/pg_proc can't shadow the catalog; Security
    -- P3 / Reviewer L1 on #1290) for this block only, then restore it.
    v_search_path := pg_catalog.current_setting('search_path');
    PERFORM pg_catalog.set_config('search_path', 'pg_catalog, pg_temp', true);
    FOR r IN
        SELECT p.oid::regprocedure::text AS sig, n.nspname, p.proname,
               oidvectortypes(p.proargtypes) AS args, o.rolname
        FROM pg_proc p
        JOIN pg_namespace n ON n.oid = p.pronamespace
        JOIN pg_roles o ON o.oid = p.proowner
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND o.rolcanlogin
          AND NOT o.rolsuper
        ORDER BY 1
    LOOP
        IF v_migrator <> '' AND r.rolname = v_migrator AND r.sig = ANY (v_rd2_helpers) THEN
            v_rd2_exempt := v_rd2_exempt + 1;
            RAISE NOTICE '%', format(
                'R-D2: SECURITY DEFINER helper %s.%s(%s) owner %s can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3',
                quote_ident(r.nspname), quote_ident(r.proname), r.args, quote_ident(r.rolname));
        ELSE
            problems := problems || format('SECURITY DEFINER helper %s owner %I can LOGIN (must be NOLOGIN)', r.sig, r.rolname);
        END IF;
    END LOOP;
    PERFORM pg_catalog.set_config('search_path', v_search_path, true);

    -- #1196 Security P3: DEFINER must not be owned by a superuser outside CI.
    -- Exemption is explicit arggon.check_ci=1 only (not session is_superuser).
    problems := problems || ARRAY(
        SELECT format('SECURITY DEFINER helper public.%I owner %I is a superuser (forbidden outside CI)', p.proname, mint_owner.rolname)
        FROM pg_proc p
        JOIN pg_roles mint_owner ON mint_owner.oid = p.proowner
        WHERE p.pronamespace = 'public'::regnamespace
          AND p.prosecdef
          AND p.proname IN (
              'purge_authorization_mint',
              'purge_state_mark_export_completed',
              'purge_state_ensure_pending',
              'purge_state_transition',
              'platform_subscription_invoice_mark_authorized',
              'platform_subscription_credit_note_mark_authorized',
              'platform_subscription_invoice_attempts_purge_expired',
              'platform_subscription_credit_note_attempts_purge_expired',
              'subscription_constancia_release_legal_hold',
              'subscription_constancia_retention_audit'
          )
          AND mint_owner.rolsuper
          AND v_ci <> '1'
    );

    -- Fail closed if the allowlisted mint is missing entirely once OperationalPurgeAuthorizations exists.
    IF to_regclass('public."OperationalPurgeAuthorizations"') IS NOT NULL
       AND NOT EXISTS (
           SELECT 1 FROM pg_proc p
           WHERE p.pronamespace = 'public'::regnamespace
             AND p.proname = 'purge_authorization_mint'
             AND p.prosecdef
       ) THEN
        problems := problems || ARRAY['SECURITY DEFINER mint public.purge_authorization_mint is missing'];
    END IF;

    -- Fail closed if the ExportCompletedAt DEFINER is missing once StoreOperationalPurgeStates exists (#1143).
    IF to_regclass('public."StoreOperationalPurgeStates"') IS NOT NULL
       AND NOT EXISTS (
           SELECT 1 FROM pg_proc p
           WHERE p.pronamespace = 'public'::regnamespace
             AND p.proname = 'purge_state_mark_export_completed'
             AND p.prosecdef
       ) THEN
        problems := problems || ARRAY['SECURITY DEFINER helper public.purge_state_mark_export_completed is missing'];
    END IF;

    -- #1143 Security P2 / Reviewer M1: StoreOperationalPurgeStates is SELECT-only for the app.
    -- Episode/status/export/auth/checkpoint writes go through DEFINER helpers only.
    IF to_regclass('public."StoreOperationalPurgeStates"') IS NOT NULL
       AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
        IF has_table_privilege('arggon_app', 'public."StoreOperationalPurgeStates"', 'INSERT') THEN
            problems := problems || ARRAY['arggon_app must not INSERT StoreOperationalPurgeStates'];
        END IF;
        IF has_table_privilege('arggon_app', 'public."StoreOperationalPurgeStates"', 'UPDATE') THEN
            problems := problems || ARRAY['arggon_app must not UPDATE StoreOperationalPurgeStates'];
        END IF;
        problems := problems || ARRAY(
            SELECT format('arggon_app must not UPDATE StoreOperationalPurgeStates.%s', c.col)
            FROM unnest(ARRAY[
                'StoreId',
                'SuspendedAt',
                'PurgeEligibleAt',
                'ExportCompletedAt',
                'Status',
                'LastCompletedStep',
                'CountsJson',
                'CreatedAt',
                'UpdatedAt',
                'ConsumedAuthorizationId'
            ]) AS c(col)
            WHERE has_column_privilege(
                'arggon_app',
                'public."StoreOperationalPurgeStates"',
                c.col,
                'UPDATE')
        );
    END IF;

    -- Fail closed if ensure_pending / transition DEFINER helpers are missing once the table exists.
    IF to_regclass('public."StoreOperationalPurgeStates"') IS NOT NULL THEN
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'purge_state_ensure_pending'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.purge_state_ensure_pending is missing'];
        END IF;
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'purge_state_transition'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.purge_state_transition is missing'];
        END IF;
    END IF;

    -- #974 / #1162: mark_authorized DEFINER helpers required once invoice table exists.
    IF to_regclass('public."PlatformSubscriptionInvoices"') IS NOT NULL THEN
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_invoice_mark_authorized'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.platform_subscription_invoice_mark_authorized is missing'];
        END IF;
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_credit_note_mark_authorized'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.platform_subscription_credit_note_mark_authorized is missing'];
        END IF;
    END IF;

    -- #974 M5: attempts_purge_expired DEFINER required once attempts table exists (EXECUTE withheld).
    IF to_regclass('public."PlatformSubscriptionInvoiceAttempts"') IS NOT NULL THEN
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_invoice_attempts_purge_expired'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.platform_subscription_invoice_attempts_purge_expired is missing'];
        END IF;
    END IF;
    IF to_regclass('public."PlatformSubscriptionCreditNoteAttempts"') IS NOT NULL THEN
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_credit_note_attempts_purge_expired'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.platform_subscription_credit_note_attempts_purge_expired is missing'];
        END IF;
    END IF;

    -- #745 B2 retention: no table-level UPDATE; column UPDATE only on RetainUntil/LegalHold.
    IF to_regclass('public."SubscriptionConstancias"') IS NOT NULL
       AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
        IF EXISTS (
            SELECT 1
            FROM information_schema.table_privileges
            WHERE grantee = 'arggon_app'
              AND table_schema = 'public'
              AND table_name = 'SubscriptionConstancias'
              AND privilege_type = 'UPDATE'
        ) THEN
            problems := problems || ARRAY['arggon_app must not have table-level UPDATE on SubscriptionConstancias'];
        END IF;
        problems := problems || ARRAY(
            SELECT format('arggon_app must not UPDATE SubscriptionConstancias.%s', c.col)
            FROM unnest(ARRAY[
                'Id', 'StoreId', 'StoreSubscriptionId', 'CancellationRequestId',
                'Kind', 'TramiteId', 'RequestedAt', 'DueByAt', 'Channel', 'DeliveryStatus',
                'ContentBody', 'TemplateKey', 'CreatedAt', 'DecidedAt', 'EffectiveAt'
            ]) AS c(col)
            WHERE has_column_privilege(
                'arggon_app',
                'public."SubscriptionConstancias"',
                c.col,
                'UPDATE')
        );
        -- #1197 Security P3: SentAt was dropped in #1181/#1180. Nested IF so
        -- has_column_privilege is never called when the column is absent.
        IF EXISTS (
            SELECT 1
            FROM pg_attribute a
            JOIN pg_class rel ON rel.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = rel.relnamespace
            WHERE n.nspname = 'public'
              AND rel.relname = 'SubscriptionConstancias'
              AND a.attname = 'SentAt'
              AND NOT a.attisdropped
              AND a.attnum > 0
        ) THEN
            IF has_column_privilege(
                'arggon_app',
                'public."SubscriptionConstancias"',
                'SentAt',
                'UPDATE') THEN
                problems := problems || ARRAY['arggon_app must not UPDATE SubscriptionConstancias.SentAt'];
            END IF;
        END IF;
        IF NOT has_column_privilege('arggon_app', 'public."SubscriptionConstancias"', 'RetainUntil', 'UPDATE') THEN
            problems := problems || ARRAY['arggon_app must UPDATE SubscriptionConstancias.RetainUntil'];
        END IF;
        IF NOT has_column_privilege('arggon_app', 'public."SubscriptionConstancias"', 'LegalHold', 'UPDATE') THEN
            problems := problems || ARRAY['arggon_app must UPDATE SubscriptionConstancias.LegalHold'];
        END IF;
        -- Release DEFINER must exist and stay unexecutable by arggon_app until Legal enables it.
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'subscription_constancia_release_legal_hold'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.subscription_constancia_release_legal_hold is missing'];
        ELSIF has_function_privilege(
            'arggon_app',
            'public.subscription_constancia_release_legal_hold(uuid, text, uuid)',
            'EXECUTE') THEN
            problems := problems || ARRAY['arggon_app must not EXECUTE subscription_constancia_release_legal_hold yet'];
        END IF;
        -- Architect M5: retention audit trigger function must be SECURITY DEFINER
        IF NOT EXISTS (
            SELECT 1 FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'subscription_constancia_retention_audit'
              AND p.prosecdef
        ) THEN
            problems := problems || ARRAY['SECURITY DEFINER helper public.subscription_constancia_retention_audit is missing'];
        END IF;
        IF to_regclass('public."SubscriptionConstanciaRetentionEvents"') IS NOT NULL THEN
            IF has_table_privilege('arggon_app', 'public."SubscriptionConstanciaRetentionEvents"', 'INSERT') THEN
                problems := problems || ARRAY['arggon_app must not INSERT SubscriptionConstanciaRetentionEvents'];
            END IF;
        END IF;
    END IF;

    -- #974 Reviewer M1 / Security P2: CAE/QR + immutable identity column UPDATE denied.
    -- Security P3: consult columns positively asserted as UPDATEable for arggon_app.
    IF to_regclass('public."PlatformSubscriptionInvoices"') IS NOT NULL
       AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
        problems := problems || ARRAY(
            SELECT format('arggon_app must not UPDATE PlatformSubscriptionInvoices.%s', c.col)
            FROM unnest(ARRAY[
                'Cae', 'CaeFchVto', 'QrJson', 'QrUrl',
                'Id', 'StoreId', 'StoreSubscriptionId', 'SubscriptionChargeId',
                'SubscriptionInvoiceHookId', 'AuthorizedPaymentId', 'IssuerId',
                'CreatedAt', 'Environment', 'IssuingMode', 'CondicionIvaReceptorId'
            ]) AS c(col)
            WHERE has_column_privilege(
                'arggon_app',
                'public."PlatformSubscriptionInvoices"',
                c.col,
                'UPDATE')
        );
        problems := problems || ARRAY(
            SELECT format('arggon_app must not UPDATE PlatformSubscriptionCreditNotes.%s', c.col)
            FROM unnest(ARRAY[
                'Cae', 'CaeFchVto', 'QrJson', 'QrUrl',
                'Id', 'StoreId', 'OriginalInvoiceId', 'IssuerId',
                'CreatedAt', 'Environment', 'IssuingMode'
            ]) AS c(col)
            WHERE has_column_privilege(
                'arggon_app',
                'public."PlatformSubscriptionCreditNotes"',
                c.col,
                'UPDATE')
        );

        -- Positive: consult columns must be UPDATEable (worker FECompConsultar path).
        IF EXISTS (
            SELECT 1 FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name = 'PlatformSubscriptionInvoices'
              AND column_name = 'LastConsultedAt'
        ) THEN
            problems := problems || ARRAY(
                SELECT format('arggon_app must UPDATE PlatformSubscriptionInvoices.%s', c.col)
                FROM unnest(ARRAY['LastConsultedAt', 'LastConsultResponseXml']) AS c(col)
                WHERE NOT has_column_privilege(
                    'arggon_app',
                    'public."PlatformSubscriptionInvoices"',
                    c.col,
                    'UPDATE')
            );
            problems := problems || ARRAY(
                SELECT format('arggon_app must UPDATE PlatformSubscriptionCreditNotes.%s', c.col)
                FROM unnest(ARRAY['LastConsultedAt', 'LastConsultResponseXml']) AS c(col)
                WHERE NOT has_column_privilege(
                    'arggon_app',
                    'public."PlatformSubscriptionCreditNotes"',
                    c.col,
                    'UPDATE')
            );
        END IF;
    END IF;

    -- Architect H10 / #1197: PUBLIC must not have CREATE on schema public (revoked in #1181 mig).
    -- Post-deploy read-only confirm on managed Postgres: scripts/db/verify-revoke-create-public.sql
    IF EXISTS (
        SELECT 1
        FROM pg_namespace n
        CROSS JOIN LATERAL aclexplode(coalesce(n.nspacl, acldefault('n', n.nspowner))) a
        WHERE n.nspname = 'public'
          AND a.grantee = 0
          AND a.privilege_type = 'CREATE'
    ) THEN
        problems := problems || ARRAY['PUBLIC must not have CREATE on schema public'];
    END IF;

    -- Security / Data L2 (c49328a8 follow-up): attempt tables must block UPDATE (append-only).
    problems := problems || ARRAY(
        SELECT format('BEFORE UPDATE append-only trigger missing or disabled on %s', t.tbl)
        FROM unnest(ARRAY[
            'PlatformSubscriptionInvoiceAttempts',
            'PlatformSubscriptionCreditNoteAttempts'
        ]) AS t(tbl)
        WHERE to_regclass(format('public.%I', t.tbl)) IS NOT NULL
          AND NOT EXISTS (
            SELECT 1
            FROM pg_trigger tg
            JOIN pg_proc p ON p.oid = tg.tgfoid
            WHERE tg.tgrelid = format('public.%I', t.tbl)::regclass
              AND NOT tg.tgisinternal
              AND tg.tgenabled IN ('O', 'A')
              AND (tg.tgtype & 2) = 2    -- BEFORE
              AND (tg.tgtype & 16) = 16  -- UPDATE
              AND (tg.tgtype & 1) = 1    -- FOR EACH ROW
              AND p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_attempt_block_update'
        )
    );

    -- Security / Data L2: attempt tables must block TRUNCATE (append-only).
    problems := problems || ARRAY(
        SELECT format('BEFORE TRUNCATE append-only trigger missing or disabled on %s', t.tbl)
        FROM unnest(ARRAY[
            'PlatformSubscriptionInvoiceAttempts',
            'PlatformSubscriptionCreditNoteAttempts'
        ]) AS t(tbl)
        WHERE to_regclass(format('public.%I', t.tbl)) IS NOT NULL
          AND NOT EXISTS (
            SELECT 1
            FROM pg_trigger tg
            JOIN pg_proc p ON p.oid = tg.tgfoid
            WHERE tg.tgrelid = format('public.%I', t.tbl)::regclass
              AND NOT tg.tgisinternal
              AND tg.tgenabled IN ('O', 'A')
              AND (tg.tgtype & 2) = 2    -- BEFORE
              AND (tg.tgtype & 32) = 32 -- TRUNCATE (statement)
              AND p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_attempt_block_truncate'
        )
    );

    -- #1187: CreatedXactId must be forced by an enabled BEFORE INSERT trigger on both attempt
    -- tables, so arggon_app cannot pre-seed a predicted xid that a later release would trust.
    problems := problems || ARRAY(
        SELECT format('BEFORE INSERT trigger forcing %s.CreatedXactId is missing or disabled', t.tbl)
        FROM unnest(ARRAY[
            'PlatformSubscriptionInvoiceAttempts',
            'PlatformSubscriptionCreditNoteAttempts'
        ]) AS t(tbl)
        WHERE EXISTS (
            SELECT 1 FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name = t.tbl
              AND column_name = 'CreatedXactId'
        )
          AND NOT EXISTS (
            SELECT 1
            FROM pg_trigger tg
            JOIN pg_proc p ON p.oid = tg.tgfoid
            WHERE tg.tgrelid = format('public.%I', t.tbl)::regclass
              AND NOT tg.tgisinternal
              AND tg.tgenabled IN ('O', 'A')
              AND (tg.tgtype & 2) = 2   -- BEFORE
              AND (tg.tgtype & 4) = 4   -- INSERT
              AND (tg.tgtype & 1) = 1   -- FOR EACH ROW
              AND p.pronamespace = 'public'::regnamespace
              AND p.proname = 'platform_subscription_attempt_force_created_xact_id'
        )
    );

    -- #745 B2 / Security P3 / Reviewer: RetentionEvents CreatedXactId forced on BEFORE INSERT;
    -- same guard must also cover BEFORE UPDATE + BEFORE DELETE (append-only).
    problems := problems || ARRAY(
        SELECT format('BEFORE INSERT trigger forcing %s.CreatedXactId is missing or disabled', t.tbl)
        FROM unnest(ARRAY['SubscriptionConstanciaRetentionEvents']) AS t(tbl)
        WHERE EXISTS (
            SELECT 1 FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name = t.tbl
              AND column_name = 'CreatedXactId'
        )
          AND NOT EXISTS (
            SELECT 1
            FROM pg_trigger tg
            JOIN pg_proc p ON p.oid = tg.tgfoid
            WHERE tg.tgrelid = format('public.%I', t.tbl)::regclass
              AND NOT tg.tgisinternal
              AND tg.tgenabled IN ('O', 'A')
              AND (tg.tgtype & 2) = 2   -- BEFORE
              AND (tg.tgtype & 4) = 4   -- INSERT
              AND (tg.tgtype & 1) = 1   -- FOR EACH ROW
              AND p.pronamespace = 'public'::regnamespace
              AND p.proname = 'SubscriptionConstanciaRetentionEvents_guard'
        )
    );
    IF to_regclass('public."SubscriptionConstanciaRetentionEvents"') IS NOT NULL
       AND NOT EXISTS (
           SELECT 1
           FROM pg_trigger tg
           JOIN pg_proc p ON p.oid = tg.tgfoid
           WHERE tg.tgrelid = 'public."SubscriptionConstanciaRetentionEvents"'::regclass
             AND NOT tg.tgisinternal
             AND tg.tgenabled IN ('O', 'A')
             AND (tg.tgtype & 2) = 2    -- BEFORE
             AND (tg.tgtype & 8) = 8    -- DELETE
             AND (tg.tgtype & 16) = 16  -- UPDATE
             AND (tg.tgtype & 1) = 1    -- FOR EACH ROW
             AND p.pronamespace = 'public'::regnamespace
             AND p.proname = 'SubscriptionConstanciaRetentionEvents_guard'
       ) THEN
        problems := problems || ARRAY[
            'SubscriptionConstanciaRetentionEvents append-only BEFORE UPDATE/DELETE trigger missing or disabled'];
    END IF;

    -- #974 / Security #1255 P3: MonotributoTripwireAudits append-only triggers must exist
    -- and stay enabled (tgenabled <> 'D'); the guard's search_path must start with pg_catalog.
    IF to_regclass('public."MonotributoTripwireAudits"') IS NOT NULL THEN
        problems := problems || ARRAY(
            SELECT format('trigger %s on MonotributoTripwireAudits is missing or disabled', x.trg)
            FROM (VALUES
                      ('trg_MonotributoTripwireAudits_append_only'),
                      ('trg_MonotributoTripwireAudits_no_truncate')
                 ) AS x(trg)
            WHERE NOT EXISTS (
                SELECT 1
                FROM pg_trigger tg
                JOIN pg_proc p ON p.oid = tg.tgfoid
                WHERE tg.tgrelid = 'public."MonotributoTripwireAudits"'::regclass
                  AND NOT tg.tgisinternal
                  AND tg.tgname = x.trg
                  AND tg.tgenabled <> 'D'
                  AND p.pronamespace = 'public'::regnamespace
                  AND p.proname = 'MonotributoTripwireAudits_guard'
            )
        );
        IF NOT EXISTS (
            SELECT 1
            FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'MonotributoTripwireAudits_guard'
              AND p.proconfig IS NOT NULL
              AND EXISTS (
                  SELECT 1
                  FROM unnest(p.proconfig) cfg
                  WHERE cfg LIKE 'search_path=pg_catalog%'
              )
        ) THEN
            problems := problems || ARRAY[
                'MonotributoTripwireAudits_guard search_path must start with pg_catalog'];
        END IF;
    END IF;

    IF cardinality(problems) > 0 THEN
        RAISE EXCEPTION 'app role check failed: %', array_to_string(problems, '; ');
    END IF;
    PERFORM pg_catalog.set_config('search_path', v_script_search_path, true);

    IF v_rd2_exempt > 0 THEN
        RAISE NOTICE 'R-D2 SECURITY DEFINER owner exception active: % of % named helpers owned by the LOGIN migrator %, temporary until the NOLOGIN owner D3',
            v_rd2_exempt, cardinality(v_rd2_helpers), quote_ident(v_migrator);
    END IF;

    IF v_exempt IS NOT NULL THEN
        RAISE NOTICE 'app role check passed: arggon_app and its members own nothing in public; the only accepted ADMIN member is the named migrator''s admin-only membership (%)', quote_ident(pg_get_userbyid(v_exempt));
    ELSIF current_setting('server_version_num')::int >= 160000
          AND NOT EXISTS (SELECT 1 FROM pg_auth_members m WHERE m.roleid = v_app_oid AND m.admin_option) THEN
        RAISE NOTICE 'app role check passed: arggon_app and its members own nothing in public; no ADMIN membership of arggon_app is present';
    ELSE
        -- PG < 16, or an ADMIN row existed but was not exempted (voided / not accepted).
        -- Do not claim that no ADMIN membership is present.
        RAISE NOTICE 'app role check passed: arggon_app and its members own nothing in public';
    END IF;
END
$$;
