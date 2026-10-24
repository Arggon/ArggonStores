# Apply database migrations before a prod deploy (#734, #820)

Prod no longer runs EF migrations at API startup: `scripts/deploy/deploy-prod.sh` passes
`Parameters__db_automigrate=false`. Several replicas could race on startup, and a long
migration failed health checks. Dev, staging and E2E may still auto-migrate.

## Gate

`deploy-prod.sh` fails before `aspire deploy` unless `MIGRATIONS_APPLIED=yes`. Only lowercase
`yes` counts (`YES`, `Yes`, `true` or `1` don't), including when running `deploy-prod.sh` by
hand. There are two ways to satisfy it.

### Automated (default for master deploys, #820)

The prod server `postgres-zte5gyclyjcfe` (RG `ArggonStoresProd`, database `stores`) only
accepts Microsoft Entra sign-in; password auth is off. The deploy step runs under the
`arggonstores-prod-azure` service connection (AzureCLI@2), whose service principal is a
Microsoft Entra admin on the server. Before `aspire deploy` it runs
`scripts/deploy/apply-migrations.sh apply`:

1. `dotnet tool restore` (dotnet-ef pinned in `.config/dotnet-tools.json`), then
   `dotnet ef migrations bundle -p src/api/ArggonStores.Infrastructure -s src/api/ArggonStores.Api
   --self-contained -r linux-x64` from the exact commit being deployed. The build uses a
   placeholder connection string: no token exists yet.
2. `az account get-access-token --resource-type oss-rdbms` gets an Entra token. The Postgres
   user name is the admin `principalName` whose `objectId` matches the token's `oid` claim
   (`az postgres flexible-server microsoft-entra-admin list`), so nothing is configured by hand.
3. The bundle runs with `ConnectionStrings__DefaultConnection` =
   `Host=postgres-zte5gyclyjcfe.postgres.database.azure.com;Port=5432;Database=stores;Username=<admin principal>;Password=<token>;SSL Mode=Require;Command Timeout=0`.
   `Command Timeout=0` matters: Npgsql's 30s default cancels `CREATE INDEX CONCURRENTLY` and
   leaves an INVALID index (#799 QA).
4. Success sets `MIGRATIONS_APPLIED=yes` for the gate (and as output variable
   `deployProd.MIGRATIONS_APPLIED`). Any failure stops the deploy before `aspire deploy`:
   no token, the principal not an Entra admin, the build, or a migration.

Secrets: the token and the connection string live only in shell variables and that env var,
never in argv (no `--connection`; argv shows in `ps` and `/proc/*/cmdline`), never echoed,
no `set -x`. Both are registered with `##vso[task.setsecret]`. Tokens expire after about an
hour; one is fetched right before each use. Re-running is safe, because applying an
already-applied set is a no-op.

`DRY_RUN=1` never writes: it gets a token and only runs `dotnet ef migrations list`
(read-only; pending ones have no "(Applied)" marker). It fails if sign-in fails.

**Check by hand (read-only):** from the repo root of a trusted machine with the .NET SDK
pinned by `global.json` and the repo's tools restored (`dotnet tool restore`; the script also
runs it), signed in with `az login` as a principal that is an Entra admin on the server, run
`AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/apply-migrations.sh list`.
`DEPLOY_DRY_RUN` is fixed at `'0'` in the YAML and can't be set at queue time; a pipeline
DRY_RUN needs a reviewed one-off change to `'1'`.

### Entra admin for the deploy principal

The `arggonstores-prod-azure` principal was added as a Microsoft Entra admin on the server
(Gonzalo, Option A). Existing admins `api_identity-zte5gyclyjcfe` and
`db_scripts_identity-zte5gyclyjcfe` stay. To check it:
`az postgres flexible-server microsoft-entra-admin list -g ArggonStoresProd -s postgres-zte5gyclyjcfe`.
To undo it: `az postgres flexible-server microsoft-entra-admin delete -g ArggonStoresProd -s postgres-zte5gyclyjcfe -i <objectId>`.
Without it, every automatic deploy stops at the migrations step, and only a manual run
with `migrationsApplied` can deploy.

Backups: Azure Flexible Server automated backups give point-in-time restore. For a risky
migration (large table rewrite, data backfill), take and verify an explicit backup first
and run the release through the manual path below.

### Manual (runtime parameter)

If the migrations were applied by hand (or the deploy principal can't sign in), run the
pipeline manually (Run pipeline > master) and tick the runtime parameter
**`migrationsApplied`** ("Prod migrations already applied by hand"). It defaults to false
and maps to `MIGRATIONS_APPLIED=yes`, which skips the bundle step; no UI pipeline variable is
needed. When running `deploy-prod.sh` by hand, only lowercase `yes` skips it.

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
