# Apply database migrations before a prod deploy (#734)

Prod no longer runs EF migrations at API startup: `scripts/deploy/deploy-prod.sh` passes
`Parameters__db_automigrate=false`. Several replicas could race on startup, and a long
migration failed health checks. Dev, staging and E2E may still auto-migrate.

## Gate

`deploy-prod.sh` fails before `aspire deploy` unless `MIGRATIONS_APPLIED=yes` is set (for
example as a queue-time variable in the `arggonstores-prod` pipeline). Set it only after
the steps below are done for the release being deployed, or after confirming it adds no
migrations.

## Steps (every release)

1. Check whether the release adds migrations: compare
   `src/**/Migrations/` between the deployed commit and the release commit, or
   `dotnet ef migrations list` against prod (read-only; lists pending ones).
2. If none are pending, set `MIGRATIONS_APPLIED=yes` and deploy.
3. Otherwise take a backup/snapshot first, then apply them with the EF migrations bundle
   from the release commit, with `lock_timeout` and `statement_timeout` set, from a fresh
   process. Re-run from a new process on failure; never retry inside an open session.
   The #759 payment-id migrations are the worked example: see step 2 of
   [backfill-payment-ids.md](backfill-payment-ids.md).
4. Verify (no pending migrations, no INVALID indexes), then deploy with
   `MIGRATIONS_APPLIED=yes`.

Migrations must be additive/backward compatible, because the old app version keeps running
against the new schema until the rollout finishes.
