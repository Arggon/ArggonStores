# Apply database migrations before a prod deploy (#734, #820)

Prod no longer runs EF migrations at API startup: `scripts/deploy/deploy-prod.sh` passes
`Parameters__db_automigrate=false`. Several replicas could race on startup, and a long
migration failed health checks. Dev, staging and E2E may still auto-migrate.

## Gate

`deploy-prod.sh` fails before `aspire deploy` unless `MIGRATIONS_APPLIED=yes`. Only lowercase
`yes` is accepted (`YES`, `Yes`, `true` or `1` fail the gate), including when running
`deploy-prod.sh` by hand. There are two
ways to satisfy it.

### Automated (default for master deploys, #820)

When the secret `PROD_DB_CONNECTION_STRING` exists in variable group `arggonstores-prod`
(an Npgsql string for the prod `stores` database, `SSL Mode=Require`), the deploy step runs
`scripts/deploy/apply-migrations.sh apply` before `aspire deploy`:

1. `dotnet tool restore` (dotnet-ef pinned in `.config/dotnet-tools.json`), then
   `dotnet ef migrations bundle -p src/api/ArggonStores.Infrastructure -s src/api/ArggonStores.Api
   --self-contained -r linux-x64` from the exact commit being deployed.
2. The bundle runs against prod with `ConnectionStrings__DefaultConnection` exported and
   `;Command Timeout=0` appended (any existing `Command Timeout` is overridden). Npgsql's 30s
   default cancels `CREATE INDEX CONCURRENTLY` and leaves an INVALID index (#799 QA).
3. Success sets `MIGRATIONS_APPLIED=yes` for the gate (and as output variable
   `deployProd.MIGRATIONS_APPLIED`); any failure stops the deploy before `aspire deploy`.

The connection string is never echoed, the scripts never use `set -x`, and it is registered
with `##vso[task.setsecret]` on top of ADO's secret masking. It is unset before `aspire deploy`.
Applying an already-applied set is a no-op, so re-running a deploy is safe.

The connection string is only passed through the environment (`ConnectionStrings__DefaultConnection`,
read by `PosDbContextFactory`), never as `--connection`, so it never appears in `ps` or
`/proc/*/cmdline` on the agent.

**First use:** right after adding `PROD_DB_CONNECTION_STRING`, confirm that the read-only
`migrations list` connects (firewall, credentials) before the first real master deploy relies
on it. `DEPLOY_DRY_RUN` is fixed at `'0'` in the YAML (not settable at queue time), so either
run `scripts/deploy/apply-migrations.sh list` from the repo root of a trusted machine (it
needs the .NET SDK pinned by `global.json` and the repo's tools restored with
`dotnet tool restore`; the script also runs the restore) with the variable
exported (read it from Key Vault, not typed on the command line), or do a one-off DRY_RUN
deploy with a reviewed change of `DEPLOY_DRY_RUN` to `'1'`.

`DRY_RUN=1` never writes: with the secret present it only runs `dotnet ef migrations list`
(read-only; pending ones have no "(Applied)" marker).

Backups: Azure Flexible Server automated backups give point-in-time restore. For a risky
migration (large table rewrite, data backfill), take and verify an explicit backup first
and run the release through the manual path below.

### Manual (runtime parameter)

If the secret isn't configured, or the migrations were applied by hand, run the pipeline
manually (Run pipeline > master) and tick the runtime parameter
**`migrationsApplied`** ("Prod migrations already applied by hand"). It defaults to false
and maps to `MIGRATIONS_APPLIED=yes`; no UI pipeline variable is needed. Note that if the
secret *is* configured, the bundle still runs (idempotent) and its failure still stops the deploy.

Manual steps:

1. Check whether the release adds migrations: compare `src/**/Migrations/` between the
   deployed commit and the release commit, or `dotnet ef migrations list` against prod.
2. If any are pending, take a backup first, then apply them with the EF bundle from the
   release commit, with `Command Timeout=0`, from a fresh process. Re-run from a new process
   on failure; never retry inside an open session. Worked example: step 2 of
   [backfill-payment-ids.md](backfill-payment-ids.md).
3. Verify (no pending migrations, no INVALID indexes:
   `select indexrelid::regclass from pg_index where not indisvalid;`), then run the
   pipeline with `migrationsApplied` ticked.

## If the migration step fails

The deploy stops; the running app is untouched. Read the step log (the connection string is
masked), drop any INVALID index left behind, fix the cause, and re-run the pipeline (a new
process). Do not tick `migrationsApplied` to skip a failing migration.

## Rollback

EF migrations are applied forward only; the deploy never runs `Down` migrations.

- Roll back the app by redeploying the previous revision: re-run the pipeline for the
  previous master commit (its bundle is a no-op because the schema is already newer), or
  in Azure switch the `api` Container App traffic back to the previous revision.
- This only works because **migrations must stay backward compatible** (additive: new
  nullable columns/tables/indexes; drop or rename only in a later release once no running
  version uses them). The old app version also runs against the new schema during every
  rollout.
- A destructive schema rollback is a restore from backup (point-in-time restore), needs
  Gonzalo's explicit OK, and loses writes made after the restore point.
