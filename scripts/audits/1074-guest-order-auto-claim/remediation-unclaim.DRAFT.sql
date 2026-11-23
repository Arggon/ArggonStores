













\set ON_ERROR_STOP on

\echo 'REFUSING TO RUN: this is a DRAFT. Replace this guard after Gonzalo approves,'
\echo 'and pass -v order_ids as a comma-separated uuid list (see comments).'
DO $$ BEGIN
  RAISE EXCEPTION 'remediation-unclaim.DRAFT.sql blocked: no Gonzalo approval guard cleared';
END $$;
















