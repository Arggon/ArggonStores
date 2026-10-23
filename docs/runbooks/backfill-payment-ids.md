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
- It works in batches of `--batch-size` rows (default 5000). Each batch runs in its own transaction with `SET LOCAL lock_timeout` (default `5s`) and `FOR UPDATE SKIP LOCKED`.
  - Rows skipped because the app holds them locked are counted again and retried (5 rounds, 2 s apart).
  - If rows are still locked after that, the job fails without building the unique index. Re-run it.

## 0. Pick the target database

The job uses `ConnectionStrings__DefaultConnection`, the same setting as the API. Set it explicitly in the shell you run from and check the host before doing anything:

```bash
export ConnectionStrings__DefaultConnection='Host=<prod-host>;Database=<db>;Username=<user>;Password=<from Key Vault>;SSL Mode=Require'
psql "host=<prod-host> dbname=<db> user=<user> sslmode=require" -v ON_ERROR_STOP=1 -c 'select current_database(), inet_server_addr(), now();'
```

Never paste the password on the command line in shared terminals. Read it from Key Vault into the variable.

## 1. Backup, and verify it finished (C3)

```bash
pg_dump "host=<prod-host> dbname=<db> user=<user> sslmode=require" -Fc -f arggonstores-pre759-$(date +%Y%m%d%H%M).dump
echo "exit=$?"                                # must be 0
pg_restore --list arggonstores-pre759-*.dump | grep -c 'TABLE DATA'   # non-zero
pg_restore --list arggonstores-pre759-*.dump | grep '"PaymentTransactions"'
```

If you use Azure Flexible Server backups instead, record the restore point time and confirm the latest automated backup is listed as completed in the portal.

## 2. Dry run

```bash
dotnet run --project scripts/ArggonStores.DbScripts -- backfill-payment-ids --dry-run
```

It prints the candidate count, up to 10 `SAMPLE <id>: ProviderReference=<value>` lines and any duplicate groups. Check that the samples look like MP payment ids (digits only).

## 3. Duplicates

If duplicates are listed (exit code 3), stop. Each line names the provider, the payment id and every transaction id involved. They need a manual decision (they may be real double charges) and are never auto-resolved.

## 4. Real run (before the deploy)

```bash
dotnet run --project scripts/ArggonStores.DbScripts -- backfill-payment-ids
```

It backfills, checks for duplicates again, then builds and verifies all four indexes.

- `--skip-index` backfills only.
- Re-running is safe: zero rows are updated and valid indexes are kept.
- Exit codes: 0 success, 3 duplicates found, 1 other failure.

Run it **before** deploying, so that the API's startup auto-migrate (`Database:AutoMigrate`, tracked in #734) finds valid indexes and finishes immediately. The auto-migrate path itself is unchanged here.

Manual SQL against prod: always use `psql -v ON_ERROR_STOP=1 -1 -f <file>` (no `-1` for `CONCURRENTLY` statements).

## 5. Verify

- `GET /health` includes `payment_indexes`. It must be `Healthy`. `Degraded` lists each index that is `Missing` or `Invalid`.
- The API also logs a warning about 30 s after startup when any of the indexes is not valid.

## If an index build is interrupted

An interrupted `CONCURRENTLY` build leaves an INVALID index. Re-run the job: it drops the INVALID copy and rebuilds. The migration does the same and fails loudly (so it is not recorded as applied) if an index is still invalid. To do it by hand:
`DROP INDEX CONCURRENTLY IF EXISTS "<name>";`, then re-run the job.

## Until the job runs

- Same-order duplicates are already prevented by the order row lock.
- A legacy numeric `ProviderReference` is treated as that row's payment id.
- The cross-order guarantee only exists once the unique index is built. The health check reports it as missing until then.

## Follow-up (planned)

Once prod has been backfilled and the index is valid, add a migration that runs `CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS` for `UX_PaymentTransactions_Provider_ProviderPaymentId`, with the same drop-invalid and verify steps. Then fresh environments (dev, e2e, rebuilt databases) converge without running the job. Board task: `task-payment-id-index-migration`.

## Rollback

The Down migration of `AddPaymentIdsAndOrderAttention` is lossy: it drops every payment id and attention flag written after the deploy. In prod, restore from the backup in step 1 instead.
