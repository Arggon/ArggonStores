# Runbook: backfill-payment-ids (#759)

Copies legacy MercadoPago payment ids from `PaymentTransactions.ProviderReference` into `ProviderPaymentId`, then builds the global unique index `UX_PaymentTransactions_Provider_ProviderPaymentId` with `CREATE UNIQUE INDEX CONCURRENTLY`.

**Prod requires Gonzalo's explicit OK and a fresh backup (C3) first.**

## What it touches

- It only updates rows where `ProviderPaymentId IS NULL` and `ProviderReference` is all digits. Preference ids and other values are left alone.
- It deletes nothing and never changes `ProviderReference` or any other existing column.
- It works in batches of `--batch-size` rows (default 5000). Each batch runs in its own transaction with `SET LOCAL lock_timeout` (default `5s`) and `FOR UPDATE SKIP LOCKED`.

## Steps

1. Dry run. It reports the candidate count and any duplicate groups:
   `dotnet run --project scripts/ArggonStores.DbScripts -- backfill-payment-ids --dry-run`
2. If duplicates are listed (exit code 3), stop. Each line names the provider, the payment id and every transaction id involved. They need a manual decision (they may be real double charges) and are never auto-resolved.
3. Real run:
   `dotnet run --project scripts/ArggonStores.DbScripts -- backfill-payment-ids`
   It backfills, checks for duplicates again, creates the index CONCURRENTLY and verifies `pg_index.indisvalid`.
   - `--skip-index` backfills only.
   - Re-running is safe: zero rows are updated and the index is `IF NOT EXISTS`.

Exit codes: 0 success, 3 duplicates found, 1 other failure.

## If the index build is interrupted

An interrupted `CONCURRENTLY` build leaves an INVALID index, and the job then fails its validity check. Drop the index and re-run:
`DROP INDEX CONCURRENTLY IF EXISTS "UX_PaymentTransactions_Provider_ProviderPaymentId";`

The same applies to the migration `AddAttentionAndRestoreIndexes` (its three indexes use `CREATE INDEX CONCURRENTLY IF NOT EXISTS`).

## Until the job runs

Same-order duplicates are already prevented by the order row lock. A legacy numeric `ProviderReference` is treated as that row's payment id. The cross-order guarantee only exists once the index is built.
