# Runbook: AddCatalogOwnership migration (#729, PR #800)

Migration `20261023184432_AddCatalogOwnership` adds `OwnerType`/`OwnerStoreId` to `Products` and `Categories`, backfills ownership, then adds the partial indexes, the CHECK constraints and the FKs.

**Prod requires Gonzalo's explicit OK and a verified backup first.**

## Expect a catalog read outage

The migration runs in one transaction and holds `ACCESS EXCLUSIVE` on `Products` and `Categories` until commit. Every catalog read (POS lookups, storefront) blocks for the whole run. DBA measured about 10 s at 500k products. Run it only in the manual pre-deploy migration window (#808).

## Settings

- **`Command Timeout=0`** on the migrate connection string. The product UPDATE alone is close to 10 s at 500k rows, so the default 30 s timeout is too tight.
- The migration starts with `SET LOCAL lock_timeout = '5s'`. If another long transaction holds `Products` or `Categories`, it fails fast with `lock_timeout` instead of queueing (and blocking every reader behind it). It rolls back cleanly. Find the blocker (`pg_stat_activity`), wait for it or end it, and re-run.

## Verify

The backfill logs two `NOTICE` lines with the counts per bucket (products: store-owned / platform multi-store / platform unlinked; categories: store-owned / platform mixed / platform empty). Record them in the deploy notes. The backfill is idempotent: re-running it changes nothing.
