\set ON_ERROR_STOP on
-- PR-B (#945, Security P2-2): read-only least-privilege gate for the API's own login
-- (api_db_identity-<uniqueString>). Interim gate until #958 (#949 strict mode) replaces it.
-- Owner: Data. Run before the PR-B deploy and again after cutover:
--   PGOPTIONS="-c arggon.api_login=api_db_identity-zte5gyclyjcfe -c arggon.migrator=<migrator role>" \
--     psql "$CONN" -v ON_ERROR_STOP=1 -f scripts/db/check-api-login-least-privilege.sql
--   (with Entra: also -c arggon.api_principal_id=<az identity principalId>)
-- These settings are required (no hardcoded migrator name). Exits non-zero (psql exit 3)
-- via RAISE EXCEPTION when the login:
--   * is missing, or a required setting is missing, or the migrator role doesn't exist
--   * is superuser, or has CREATEROLE, CREATEDB, BYPASSRLS or REPLICATION
--   * is a member (MEMBER, inherited or not) of any pg_* predefined role
--   * has CREATE on schema public or on the current database
--   * directly owns any relation, sequence, view, function, type or schema in any
--     non-system schema
--   * owns any SECURITY DEFINER function, or can EXECUTE one outside pg_catalog and
--     information_schema (none is intended)
--   * owns, or is a member of the owner of, any database
--   * is a member of the migrator, of an owner of any object in public, or of azure_pg_admin
--   * defines any default privileges, or is a direct grantee of any (they belong to arggon_app)
--   * is an Entra (pgaadauth) administrator, cannot log in, or its Entra object id doesn't
--     match arggon.api_principal_id
--   * lacks SELECT or INSERT (checked separately) on any public table (__EFMigrationsHistory:
--     SELECT only) or USAGE on a public sequence; has TRUNCATE, REFERENCES or TRIGGER on any
--     public table; has UPDATE/DELETE on the append-only OrderAttentionHistory or
--     StoreProductOverrideHistory, or any DML on __EFMigrationsHistory
-- Entra checks fail CLOSED: if there are no pgaadauth labels at all, or azure_pg_admin is
-- missing, the check raises, unless arggon.local_test_no_entra=on (local/CI containers only;
-- never set it against Azure). The R0 rehearsal on the restored copy must also run this
-- script against a known Entra admin and show it flagged ("is an Entra administrator").
-- It changes nothing and prints only role, object and database names.
DO $$
DECLARE
    login text := nullif(current_setting('arggon.api_login', true), '');
    migrator text := nullif(current_setting('arggon.migrator', true), '');
    principal_id text := nullif(current_setting('arggon.api_principal_id', true), '');
    no_entra_raw text := nullif(current_setting('arggon.local_test_no_entra', true), '');
    no_entra_ok boolean := coalesce(no_entra_raw, 'off') = 'on';
    on_azure boolean;
    si_only text[] := ARRAY['OrderAttentionHistory']
        || coalesce(string_to_array(nullif(current_setting('arggon.select_insert_only_tables', true), ''), ','), ARRAY[]::text[]);
    lid oid;
    r pg_roles%ROWTYPE;
    problems text[] := ARRAY[]::text[];
BEGIN
    IF login IS NULL THEN
        RAISE EXCEPTION 'api login check failed: set arggon.api_login (PGOPTIONS="-c arggon.api_login=<login>")';
    END IF;
    IF migrator IS NULL THEN
        RAISE EXCEPTION 'api login check failed: set arggon.migrator (PGOPTIONS="-c arggon.migrator=<role>")';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = migrator) THEN
        RAISE EXCEPTION 'api login check failed: migrator role % does not exist', migrator;
    END IF;
    -- The no-Entra override is for local test containers only. On Azure (azure_pg_admin or
    -- any pgaadauth label present) it must be empty from every source, including a
    -- per-role/per-database setting in pg_db_role_setting (Security P3).
    on_azure := EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'azure_pg_admin')
             OR EXISTS (SELECT 1 FROM pg_shseclabel WHERE provider = 'pgaadauth');
    IF on_azure AND no_entra_raw IS NOT NULL THEN
        RAISE EXCEPTION 'api login check failed: arggon.local_test_no_entra is set on an Azure server (must be empty)';
    END IF;
    IF EXISTS (SELECT 1 FROM pg_db_role_setting d, unnest(d.setconfig) AS c(cfg)
               WHERE c.cfg ILIKE 'arggon.local_test_no_entra=%') THEN
        RAISE EXCEPTION 'api login check failed: arggon.local_test_no_entra is persisted in pg_db_role_setting (pass it only per session in tests)';
    END IF;
    IF NOT no_entra_ok THEN
        IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'azure_pg_admin') THEN
            RAISE EXCEPTION 'api login check failed: azure_pg_admin is missing, cannot prove Entra admin status (fail closed)';
        END IF;
        IF NOT EXISTS (SELECT 1 FROM pg_shseclabel WHERE provider = 'pgaadauth') THEN
            RAISE EXCEPTION 'api login check failed: no pgaadauth labels found, cannot prove Entra admin status (fail closed)';
        END IF;
    END IF;

    SELECT * INTO r FROM pg_roles WHERE rolname = login;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'api login check failed: role % does not exist', login;
    END IF;
    lid := r.oid;

    IF NOT r.rolcanlogin THEN
        problems := problems || format('%I cannot log in (rolcanlogin is false)', login);
    END IF;

    -- N5: the login's Entra object id must match the az identity principalId.
    IF NOT no_entra_ok THEN
        IF principal_id IS NULL THEN
            RAISE EXCEPTION 'api login check failed: set arggon.api_principal_id (az identity show --query principalId)';
        END IF;
        IF principal_id !~ '^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$' THEN
            RAISE EXCEPTION 'api login check failed: arggon.api_principal_id is not a UUID';
        END IF;
        IF NOT EXISTS (SELECT 1 FROM pg_shseclabel s
                       WHERE s.provider = 'pgaadauth' AND s.classoid = 'pg_authid'::regclass AND s.objoid = lid
                         AND lower(substring(s.label FROM 'oid=([0-9a-fA-F-]{36})')) = lower(principal_id)) THEN
            problems := problems || format('%I Entra object id does not match principalId %s', login, principal_id);
        END IF;
    END IF;

    -- Expected tables must exist, or the append-only checks below would pass vacuously (D2).
    problems := problems || ARRAY(
        SELECT format('expected table public.%I is missing', t)
        FROM unnest(ARRAY['OrderAttentionHistory', '__EFMigrationsHistory']) AS t
        WHERE to_regclass(format('public.%I', t)) IS NULL);

    -- N1/D1: table privileges, one privilege at a time. Every public table needs SELECT,
    -- INSERT, UPDATE and DELETE (via arggon_app), except append-only tables (SELECT, INSERT;
    -- arggon.select_insert_only_tables adds comma-separated names, e.g. a newer table not yet
    -- granted) and __EFMigrationsHistory (SELECT only); sequences need USAGE.
    problems := problems || ARRAY(
        SELECT format('%I lacks %s on %s', login, priv, c.relname)
        FROM pg_class c CROSS JOIN unnest(ARRAY['SELECT', 'INSERT', 'UPDATE', 'DELETE']) AS priv
        WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p')
          AND NOT (c.relname = '__EFMigrationsHistory' AND priv <> 'SELECT')
          AND NOT (c.relname = ANY (si_only) AND priv IN ('UPDATE', 'DELETE'))
          AND NOT has_table_privilege(lid, c.oid, priv)
        ORDER BY 1);
    problems := problems || ARRAY(
        SELECT format('%I lacks USAGE on sequence %s', login, c.relname)
        FROM pg_class c
        WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'S'
          AND CASE WHEN c.relkind = 'S' THEN NOT has_sequence_privilege(lid, c.oid, 'USAGE') ELSE false END);
    problems := problems || ARRAY(
        SELECT format('%I has %s on %s', login, priv, c.relname)
        FROM pg_class c CROSS JOIN unnest(ARRAY['TRUNCATE', 'REFERENCES', 'TRIGGER']) AS priv
        WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p')
          AND has_table_privilege(lid, c.oid, priv)
        ORDER BY 1);
    problems := problems || ARRAY(
        SELECT format('%I has %s on append-only %s', login, x.priv, x.rel)
        FROM (VALUES ('OrderAttentionHistory', 'UPDATE'), ('OrderAttentionHistory', 'DELETE'),
                     ('__EFMigrationsHistory', 'INSERT'), ('__EFMigrationsHistory', 'UPDATE'),
                     ('__EFMigrationsHistory', 'DELETE')) AS x(rel, priv)
        WHERE to_regclass(format('public.%I', x.rel)) IS NOT NULL
          AND has_table_privilege(lid, to_regclass(format('public.%I', x.rel)), x.priv));

    IF r.rolsuper OR r.rolcreaterole OR r.rolcreatedb OR r.rolbypassrls OR r.rolreplication THEN
        problems := problems || format('%I has an elevated attribute (superuser/createrole/createdb/bypassrls/replication)', login);
    END IF;

    problems := problems || ARRAY(
        SELECT format('%I is a member of predefined role %I', login, p.rolname)
        FROM pg_roles p
        WHERE p.rolname LIKE 'pg\_%' AND p.oid <> lid AND pg_has_role(lid, p.oid, 'MEMBER')
        ORDER BY p.rolname);

    IF has_schema_privilege(lid, 'public', 'CREATE') THEN
        problems := problems || format('%I has CREATE on schema public', login);
    END IF;

    IF has_database_privilege(lid, current_database(), 'CREATE') THEN
        problems := problems || format('%I has CREATE on database %I', login, current_database());
    END IF;

    problems := problems || ARRAY(
        SELECT format('%I owns %s %I.%I', login, o.kind, o.nsp, o.name)
        FROM (
            SELECT c.relowner AS owner, n.nspname AS nsp, c.relname::text AS name,
                   CASE c.relkind WHEN 'S' THEN 'sequence' WHEN 'v' THEN 'view' WHEN 'm' THEN 'materialized view' ELSE 'relation' END AS kind
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            UNION ALL
            SELECT p.proowner, n.nspname, p.proname::text, 'function'
            FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            UNION ALL
            SELECT t.typowner, n.nspname, t.typname::text, 'type'
            FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
            WHERE t.typrelid = 0 AND t.typelem = 0
            UNION ALL
            SELECT n.nspowner, n.nspname, n.nspname::text, 'schema'
            FROM pg_namespace n
        ) o
        WHERE o.owner = lid
          AND o.nsp NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
          AND o.nsp NOT LIKE 'pg\_temp\_%' AND o.nsp NOT LIKE 'pg\_toast\_temp\_%');

    problems := problems || ARRAY(
        SELECT format('%I defines default privileges (%s)', login, d.defaclobjtype)
        FROM pg_default_acl d WHERE d.defaclrole = lid);

    problems := problems || ARRAY(
        SELECT DISTINCT format('%I is a direct grantee of default privileges of %I (%s)', login, pg_get_userbyid(d.defaclrole), a.privilege_type)
        FROM pg_default_acl d, aclexplode(d.defaclacl) a
        WHERE a.grantee = lid);

    problems := problems || ARRAY(
        SELECT format('%I owns SECURITY DEFINER function %I.%I', login, n.nspname, p.proname)
        FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
        WHERE p.prosecdef AND p.proowner = lid);

    problems := problems || ARRAY(
        SELECT format('%I can EXECUTE SECURITY DEFINER function %I.%I', login, n.nspname, p.proname)
        FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
        WHERE p.prosecdef AND p.proowner <> lid
          AND n.nspname NOT IN ('pg_catalog', 'information_schema')
          AND has_function_privilege(lid, p.oid, 'EXECUTE'));

    problems := problems || ARRAY(
        SELECT format('%I owns or is a member of the owner of database %I', login, d.datname)
        FROM pg_database d
        WHERE d.datdba = lid OR pg_has_role(lid, d.datdba, 'MEMBER'));

    problems := problems || ARRAY(
        SELECT DISTINCT format('%I is a member of %I', login, x.rolname)
        FROM (
            SELECT oid, rolname FROM pg_roles WHERE rolname IN (migrator, 'azure_pg_admin')
            UNION
            SELECT o.owner, pg_get_userbyid(o.owner) FROM (
                SELECT relowner AS owner FROM pg_class WHERE relnamespace = 'public'::regnamespace
                UNION SELECT proowner FROM pg_proc WHERE pronamespace = 'public'::regnamespace
                UNION SELECT nspowner FROM pg_namespace WHERE nspname = 'public'
            ) o
        ) x
        WHERE x.oid <> lid AND pg_has_role(lid, x.oid, 'MEMBER'));

    problems := problems || ARRAY(
        SELECT format('%I is an Entra administrator (pgaadauth label %s)', login, s.label)
        FROM pg_shseclabel s
        WHERE s.provider = 'pgaadauth' AND s.classoid = 'pg_authid'::regclass AND s.objoid = lid
          AND s.label ILIKE '%admin%');

    IF cardinality(problems) > 0 THEN
        RAISE EXCEPTION 'api login check failed: %', array_to_string(problems, '; ');
    END IF;
    RAISE NOTICE 'api login check passed: % is least-privilege', login;
END
$$;
