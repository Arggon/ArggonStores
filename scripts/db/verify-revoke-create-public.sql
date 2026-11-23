





\set ON_ERROR_STOP on
BEGIN READ ONLY;
SET LOCAL statement_timeout = '30s';
SET LOCAL lock_timeout = '2s';

DO $$
DECLARE
    public_has_create boolean;
    migrator_has_create boolean;
BEGIN
    SELECT EXISTS (
        SELECT 1
        FROM pg_namespace n
        CROSS JOIN LATERAL aclexplode(coalesce(n.nspacl, acldefault('n', n.nspowner))) a
        WHERE n.nspname = 'public'
          AND a.grantee = 0
          AND a.privilege_type = 'CREATE'
    ) INTO public_has_create;

    IF public_has_create THEN
        RAISE EXCEPTION 'verify-revoke-create-public FAILED: PUBLIC still has CREATE on schema public'
            USING ERRCODE = 'P0001';
    END IF;

    
    migrator_has_create := has_schema_privilege(current_user, 'public', 'CREATE');
    IF NOT migrator_has_create THEN
        RAISE EXCEPTION 'verify-revoke-create-public FAILED: current_user % lacks CREATE on schema public (migrations would break)',
            current_user
            USING ERRCODE = 'P0001';
    END IF;

    RAISE NOTICE 'verify-revoke-create-public: PASS (PUBLIC has no CREATE; % has CREATE)', current_user;
END
$$;

COMMIT;
