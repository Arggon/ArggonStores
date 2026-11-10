# Runbook: backfill-payment-ids (#759)

The job does two things:

- Copies legacy MercadoPago payment ids from `PaymentTransactions.ProviderReference` into `ProviderPaymentId`.
- Builds and verifies the #759 indexes with `CREATE [UNIQUE] INDEX CONCURRENTLY`:
  - `UX_PaymentTransactions_Provider_ProviderPaymentId`, the global unique index. Only this job creates it.
  - `IX_EcommerceOrders_StoreId_AttentionReason`, `IX_EcommerceOrders_AttentionResolvedBy` and `IX_StockMovements_EcommerceOrderId_ProductId_Reason`. Migration `AddAttentionAndRestoreIndexes` also creates these.

  For every index the job drops an INVALID leftover, builds the index and checks `pg_index.indisvalid`.

**Prod requires Gonzalo's explicit OK and a verified backup (C3) first.**
**Do not deploy #759 to prod before #758** (the RefundRequired/DoubleCharge UI). Without it, a paid-after-cancel or double charge is only visible in the logs (Agent Lead's call).

## What it touches

- It only updates rows where `ProviderPaymentId IS NULL` and `ProviderReference` is all digits. Preference ids are left alone.
- It deletes nothing and never changes `ProviderReference` or any other existing column.
- It covers every store. It runs raw SQL on the context's connection, so the ADR-0008 EF tenant filter never applies. The DbScripts host registers the API's `TenantContext` and leaves it unset (no store, no platform scope), so any EF query on a tenant-scoped set would throw instead of returning a partial result.
- It works in batches of `--batch-size` rows (default 5000). Each batch runs in its own transaction with `SET LOCAL lock_timeout` (default `5s`) and `FOR UPDATE SKIP LOCKED`.
  - Rows skipped because the app holds them locked are counted again and retried (5 rounds, 2 s apart).
  - If rows are still locked after that, the job fails without building the unique index. Re-run it.

## 0. Pick the target database

The job uses `ConnectionStrings__DefaultConnection`, the same setting as the API. Set it explicitly in the shell you run from and check the host before doing anything:

```bash
export ConnectionStrings__DefaultConnection='Host=<prod-host>;Database=<db>;Username=<user>;Password=<from Key Vault>;SSL Mode=Require;Command Timeout=0;Options=-c lock_timeout=5s'
psql "host=<prod-host> dbname=<db> user=<user> sslmode=require" -v ON_ERROR_STOP=1 -c 'select current_database(), inet_server_addr(), now();'
```

Never paste the password on the command line in shared terminals. Read it from Key Vault into the variable.

## 1. Backup, and verify it finished (C3)

```bash
DUMP="arggonstores-pre759-$(date +%Y%m%d%H%M).dump"   # Data L10: one explicit file, no glob
pg_dump "host=<prod-host> dbname=<db> user=<user> sslmode=require" -Fc -f "$DUMP"
echo "exit=$?"                                         # must be 0
pg_restore --list "$DUMP" | grep -c 'TABLE DATA'       # non-zero
pg_restore --list "$DUMP" | grep '"PaymentTransactions"'
```

If you use Azure Flexible Server backups instead, record the restore point time and confirm the latest automated backup is listed as completed in the portal.

## 2. Apply the migrations as a separate step (Data B1, #734, #786)

The job needs the #759 columns (`ProviderPaymentId`, `AttentionReason`, `StockMovements.Reason`), so the migrations run **before** it, and **before** the new app version is rolled out.

**Preferred: an EF migration bundle** (#786). It is a single self-contained executable, so the operator box needs neither the .NET SDK, the `dotnet-ef` tool nor the source tree. Build it in CI or on a dev box from the exact commit being deployed:

```bash
dotnet ef migrations bundle -p src/api/ArggonStores.Infrastructure -s src/api/ArggonStores.Api \
  --self-contained -r linux-x64 -o efbundle-759 --force
```

Before running it, list the migrations and check that the pending ones (no "(Applied)" marker / listed after the last applied one) are exactly the #759 migrations. Both commands are read-only:

```bash
./efbundle-759 --connection "$ConnectionStrings__DefaultConnection" --list
# or, without a bundle:
dotnet ef migrations list -p src/api/ArggonStores.Infrastructure -s src/api/ArggonStores.Api \
  --connection "$ConnectionStrings__DefaultConnection"
```

> **STOP. Do not apply to prod without Gonzalo's explicit OK** for this step, and only after the backup above is verified and automigrate is off (#734, #808).
>
> - [ ] Gonzalo's OK for step 2 received (date/who): ________
> - [ ] Backup verified
> - [ ] Deploy run with `MIGRATIONS_APPLIED=yes` (skips the pipeline's automatic apply, #821) only after this step succeeded ([migrate-before-deploy.md](migrate-before-deploy.md))

Then apply:

```bash
./efbundle-759 --connection "$ConnectionStrings__DefaultConnection"
```

`Command Timeout=0` matters (#799 QA P2): with Npgsql's default 30s, `CREATE INDEX CONCURRENTLY` waiting on older transactions is cancelled and leaves an INVALID index. The design-time factory honors an explicit `Command Timeout` (#826) and defaults to none, so keep `0` in the string for this manual run; the automated deploy bounds it at 900s instead (see [migrate-before-deploy.md#timeouts](migrate-before-deploy.md#timeouts)). `Options=-c lock_timeout=5s` is the session default; step 2 still sets `0` itself before each `CREATE INDEX CONCURRENTLY`. `dotnet ef` and the bundle both build the context through `PosDbContextFactory`, which needs `ConnectionStrings__DefaultConnection` set even when `--connection` is passed (#799 QA P3): keep the export above in the same shell.

Fallback, if no bundle is available: `dotnet ef database update -p src/api/ArggonStores.Infrastructure -s src/api/ArggonStores.Api --connection "$ConnectionStrings__DefaultConnection"`.

**Automigrate is off in prod** (#734, #808): `scripts/deploy/deploy-prod.sh` passes `db_automigrate=false`, so the app never migrates on startup. The deploy itself (#820, #821) builds the migrations bundle from the deployed commit and runs `scripts/deploy/apply-migrations.sh apply` before rolling out, **unless** it is run with the `migrationsApplied` runtime parameter (`MIGRATIONS_APPLIED=yes`). After the manual apply in this step, run the deploy with `MIGRATIONS_APPLIED=yes` so it skips that automatic apply (without it the pipeline would apply pending migrations itself; none should be left, but keep it explicit). See [migrate-before-deploy.md](migrate-before-deploy.md).

The #759 migrations are:

- `AddPaymentIdsAndOrderAttention`: one transaction, `lock_timeout` 5s, additive columns and NOT VALID constraints.
- `ValidatePaymentIdConstraints`: VALIDATE outside a transaction. Safe to retry.
- `AddAttentionAndRestoreIndexes`: CONCURRENTLY, outside a transaction.
  - It takes advisory lock `7590001` (shared with the job) with `pg_try_advisory_lock`. If the job or another migration run holds it, it fails immediately with "Advisory lock 7590001 is held". Wait and retry.
  - It aborts if another index build is in progress on those tables.
  - `lock_timeout` is 5s for the lock and the drops only. Before each `CREATE INDEX CONCURRENTLY` it is set to `0`, because the build waits for every older transaction to finish (including a still-running `pg_dump` from step 1). Expect step 2 to wait while long transactions are open. Check `pg_stat_activity` (below) rather than cancelling it.
  - Only INVALID leftovers are dropped (renamed to `<name>_inv786`, then `DROP INDEX CONCURRENTLY`). Valid copies are kept. All three are then checked for `indisvalid`.

**If step 2 fails, re-run it from a fresh process** (a new bundle or `dotnet ef` run, never a retry inside a session that is still open). On failure the advisory lock is not explicitly released. It is session-scoped, so it goes away when the failed process's connection closes. The old app version keeps working against the new schema: the change is additive.

While it runs, see what the build is waiting on (read-only):

```sql
SELECT p.pid, c.relname, p.phase, p.blocks_done, p.blocks_total
FROM pg_stat_progress_create_index p JOIN pg_class c ON c.oid = p.relid;

SELECT pid, now() - xact_start AS xact_age, state, left(query, 80)
FROM pg_stat_activity WHERE xact_start IS NOT NULL ORDER BY xact_start LIMIT 10;
```

### Dev and staging databases that applied an earlier #781 head

`20261023113530_ValidatePaymentIdConstraints` sorts before `20261023113542_AddAttentionAndRestoreIndexes`, but it was added to #781 later. A database that applied an earlier #781 head has 113542 but not 113530, and EF applies 113530 afterwards (out of order). This is harmless (VALIDATE is idempotent and doesn't depend on the indexes), and prod never ran #781, so prod applies them in order. If a dev database ends up in a confusing state, reset it (`dotnet ef database drop` then `update`) instead of editing `__EFMigrationsHistory`.

## 3. Dry run (right before the real run)

```bash
dotnet run --project scripts/ArggonStores.DbScripts -- backfill-payment-ids --dry-run
```

It prints the candidate count, up to 10 `SAMPLE <id>: ProviderReference=<value>` lines and any duplicate groups. Check that the samples look like MP payment ids (digits only).

**Duplicates** (exit code 3): stop. Each line names the provider, the payment id and every transaction id involved. They need a manual decision (they may be real double charges) and are never auto-resolved.

## 4. Real run, then roll out the app

```bash
dotnet run --project scripts/ArggonStores.DbScripts -- backfill-payment-ids
```

It backfills, checks for duplicates again, then builds and verifies all four indexes under the same advisory lock. It refuses to touch an index while another build is in progress on its table.

- `--skip-index` backfills only.
- Re-running is safe: zero rows are updated and valid indexes are kept.
- Exit codes: 0 success, 3 duplicates found, 1 other failure.

Then roll out the new app version. Its startup auto-migrate is off in prod (`db_automigrate=false`, #808); deploy it per [migrate-before-deploy.md](migrate-before-deploy.md).

Manual SQL against prod: always use `psql -v ON_ERROR_STOP=1 -1 -f <file>` (no `-1` for `CONCURRENTLY` statements).

## 5. Verify

- `GET /health` includes `payment_indexes` and it must be `Healthy`. `/health` is anonymous, so a `Degraded` result only says "need attention". The API log has a warning naming each index that is `Missing` or `Invalid`.
- The API also logs a warning about 30 s after startup when any of the indexes is not valid.

### Verification queries (after step 2 and after step 4)

```sql
-- all four #759 indexes valid (UX_... only after the job, step 4)
SELECT c.relname, i.indisvalid, i.indisready
FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
WHERE c.relname IN ('IX_EcommerceOrders_StoreId_AttentionReason', 'IX_EcommerceOrders_AttentionResolvedBy',
                    'IX_StockMovements_EcommerceOrderId_ProductId_Reason', 'UX_PaymentTransactions_Provider_ProviderPaymentId');

-- no INVALID index anywhere, no leftover renamed copies
SELECT c.relname FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE NOT i.indisvalid;
SELECT relname FROM pg_class WHERE relname LIKE '%\_inv786';

-- constraints validated
SELECT conname, convalidated FROM pg_constraint
WHERE conname IN ('CK_PaymentTransactions_RefundedAmount', 'CK_EcommerceOrders_AttentionResolvedAfterRaised',
                  'FK_EcommerceOrders_Users_AttentionResolvedBy');

-- migrations recorded
SELECT "MigrationId" FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '202610231135%' ORDER BY 1;
```

## If an index build is interrupted

An interrupted `CONCURRENTLY` build leaves an INVALID index. A failed migration is not recorded as applied, so re-running step 2 from a fresh process drops the INVALID copy and rebuilds it. Re-running the job does the same for all four indexes. To do it by hand (never on a valid index, which would briefly remove the backstop):

```sql
SELECT c.relname FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE NOT i.indisvalid;  -- confirm INVALID first
DROP INDEX CONCURRENTLY IF EXISTS "<name>";   -- top level, not inside BEGIN/-1
```

Then re-run step 2 or the job.

## Until the job runs

- Same-order duplicates are already prevented by the order row lock.
- A legacy numeric `ProviderReference` is treated as that row's payment id.
- The cross-order guarantee only exists once the unique index is built. The health check reports it as missing until then.

## Follow-up (#782 migration)

Migration `AddProviderPaymentIdUniqueIndex` (`20261028020000`) builds `UX_PaymentTransactions_Provider_ProviderPaymentId` with the same drop-invalid / `CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS` / verify steps as the other #759 indexes, plus a duplicate pre-check that aborts before the build if any `(Provider, ProviderPaymentId)` group has more than one row. Fresh environments (dev, e2e, rebuilt databases) now get the index from `MigrateAsync` without running this job. The job remains the prod backfill + repair path and is still safe to re-run (`IF NOT EXISTS`).

**Prod apply gate:** only after this job has run on prod, `/health` reports `payment_indexes` Healthy, and Gonzalo signs off. If duplicates still exist, resolve them (this job fails listing the ids; it never deletes) before applying the migration — otherwise Up raises and leaves the unique index unapplied.

## Rollback

- **Index migration only** (`AddAttentionAndRestoreIndexes` / `AddProviderPaymentIdUniqueIndex`): Down just runs `DROP INDEX CONCURRENTLY` and loses no data, but the app relies on the stock-restore backstop and the payment-id unique index, so only do it with the matching older app version running.
- **Schema**: the Down migration of `AddPaymentIdsAndOrderAttention` is lossy: it drops every payment id and attention flag written after the deploy. In prod, restore from the backup in step 1 instead.
