-- PR-B (#945, Security P2-2): read-only least-privilege gate for the API's own login
-- (api_db_identity-<uniqueString>). Interim gate until #949 replaces it with #946's
-- D13 strict mode. Owner: Data. Run before the PR-B deploy and again after cutover:
--   PGOPTIONS="-c arggon.api_login=api_db_identity-zte5gyclyjcfe" \
--     psql "$CONN" -v ON_ERROR_STOP=1 -f scripts/db/check-api-login-least-privilege.sql
-- Exits non-zero (psql exit 3 under ON_ERROR_STOP) via RAISE EXCEPTION when the login:
--   * is missing, or the arggon.api_login setting is not provided
--   * is superuser, or has CREATEROLE, CREATEDB, BYPASSRLS or REPLICATION
--   * is a member (MEMBER, inherited or not) of any pg_* predefined role
--   * has CREATE on schema public
--   * owns any SECURITY DEFINER function, or can EXECUTE one outside pg_catalog and
--     information_schema (none is intended)
--   * owns, or is a member of the owner of, any database
--   * is a member of the migrator github-actions-arggonstores, of an owner of any object in
--     public, or of azure_pg_admin
--   * is an Entra (pgaadauth) administrator
-- It changes nothing and prints only role, object and database names.
DO $$
DECLARE
    login text := nullif(current_setting('arggon.api_login', true), '');
    lid oid;
    r pg_roles%ROWTYPE;
    problems text[] := ARRAY[]::text[];
BEGIN
    IF login IS NULL THEN
        RAISE EXCEPTION 'api login check failed: set arggon.api_login (PGOPTIONS="-c arggon.api_login=<login>")';
    END IF;
    SELECT * INTO r FROM pg_roles WHERE rolname = login;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'api login check failed: role % does not exist', login;
    END IF;
    lid := r.oid;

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
            SELECT oid, rolname FROM pg_roles WHERE rolname IN ('github-actions-arggonstores', 'azure_pg_admin')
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
