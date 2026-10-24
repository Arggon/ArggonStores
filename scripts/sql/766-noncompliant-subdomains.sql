-- #766 report: existing stores whose subdomain breaks the current StoreSubdomain rule.
-- READ-ONLY: SELECT only. No data changes, no migration. Existing stores are grandfathered;
-- this list is for follow-up (contacting merchants), not for automatic renames.
-- Rule (src/shared/ArggonStores.Shared/Store/StoreSubdomain.cs): after trim + lowercase,
-- 3-63 chars of a-z, 0-9 and single hyphens, no leading/trailing hyphen, not reserved.
-- The reserved list below must match StoreSubdomain.Reserved (a unit test checks it).
-- Run with a read-only role, e.g.:
--   psql "$READONLY_DATABASE_URL" -v ON_ERROR_STOP=1 -f scripts/sql/766-noncompliant-subdomains.sql
BEGIN TRANSACTION READ ONLY;

WITH reserved(name) AS (
    VALUES
        ('www'),
        ('api'),
        ('admin'),
        ('app'),
        ('mail'),
        ('email'),
        ('smtp'),
        ('imap'),
        ('pop'),
        ('ftp'),
        ('sftp'),
        ('static'),
        ('cdn'),
        ('assets'),
        ('media'),
        ('img'),
        ('images'),
        ('files'),
        ('uploads'),
        ('auth'),
        ('login'),
        ('logout'),
        ('signin'),
        ('signup'),
        ('register'),
        ('account'),
        ('accounts'),
        ('oauth'),
        ('sso'),
        ('status'),
        ('health'),
        ('metrics'),
        ('dashboard'),
        ('manager'),
        ('pos'),
        ('marketplace'),
        ('storefront'),
        ('store'),
        ('stores'),
        ('support'),
        ('help'),
        ('docs'),
        ('blog'),
        ('news'),
        ('legal'),
        ('terms'),
        ('privacy'),
        ('dev'),
        ('staging'),
        ('stage'),
        ('test'),
        ('testing'),
        ('qa'),
        ('demo'),
        ('sandbox'),
        ('preview'),
        ('beta'),
        ('prod'),
        ('production'),
        ('root'),
        ('system'),
        ('internal'),
        ('webhook'),
        ('webhooks'),
        ('hubs'),
        ('ws'),
        ('ns1'),
        ('ns2'),
        ('localhost'),
        ('autodiscover'),
        ('autoconfig'),
        ('mta-sts'),
        ('billing'),
        ('payments'),
        ('checkout')
),
normalized AS (
    SELECT s."Id", s."Name", s."Subdomain", lower(btrim(s."Subdomain")) AS sub
    FROM "Stores" s
)
SELECT
    n."Id",
    n."Name",
    n."Subdomain",
    CASE
        WHEN length(n.sub) < 3 THEN 'too_short'
        WHEN length(n.sub) > 63 THEN 'too_long'
        WHEN n.sub !~ '^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$' OR n.sub LIKE '%--%' THEN 'invalid_characters'
        WHEN EXISTS (SELECT 1 FROM reserved r WHERE r.name = n.sub) THEN 'reserved'
    END AS violation
FROM normalized n
WHERE length(n.sub) < 3
   OR length(n.sub) > 63
   OR n.sub !~ '^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$'
   OR n.sub LIKE '%--%'
   OR EXISTS (SELECT 1 FROM reserved r WHERE r.name = n.sub)
ORDER BY violation, n."Subdomain";

ROLLBACK;
