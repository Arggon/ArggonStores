# Runbook: AddCatalogOwnership migration (#729, PR #800)

Migration `20261023184432_AddCatalogOwnership` adds `OwnerType`/`OwnerStoreId` to `Products` and `Categories`, backfills ownership, then adds the partial indexes, the CHECK constraints and the FKs.

**Prod requires Gonzalo's explicit OK and a verified backup first.**

## Expect a catalog read outage

The migration runs in one transaction and holds `ACCESS EXCLUSIVE` on `Products` and `Categories` until commit. Every catalog read (POS lookups, storefront) blocks for the whole run. DBA measured about 10 s at 500k products. Run it only in the manual pre-deploy migration window (#808).

## Settings

- **`Command Timeout=0`** on the migrate connection string. The default 30 s timeout is too tight: DBA measured a full Up of about 8 to 12 s at 500k products. The backfill runs `ANALYZE` on `Products`, `StoreProducts` and `Categories` before any UPDATE, so the timing doesn't depend on the table's existing statistics.
- The migration starts with `SET LOCAL lock_timeout = '5s'`. If another long transaction holds `Products` or `Categories`, it fails fast with `lock_timeout` instead of queueing (and blocking every reader behind it). It rolls back cleanly. Find the blocker (`pg_stat_activity`), wait for it or end it, and re-run.

### Running `dotnet ef` with the timeout

`dotnet ef` needs the connection in `ConnectionStrings__DefaultConnection` (the same setting the API reads). Passing `--connection` alone is not enough (QA on #799). Placeholders only; take the password from Key Vault and never paste it into notes or chat:

```bash
export ConnectionStrings__DefaultConnection='Host=<db-host>;Database=<db>;Username=<user>;Password=<from Key Vault>;SSL Mode=Require;Command Timeout=0;Options=-c lock_timeout=5s'
dotnet ef database update \
  --project src/api/ArggonStores.Infrastructure \
  --startup-project src/api/ArggonStores.Api \
  --connection "$ConnectionStrings__DefaultConnection"
unset ConnectionStrings__DefaultConnection
```

`Command Timeout=0` means no client-side timeout; the design-time factory honors this explicit value (#826). `lock_timeout` still guards against lock queueing: the migration sets its own, and `Options=-c lock_timeout=5s` covers the session. The automated prod deploy uses a 900s command timeout and 5s lock timeout by default.

### REQUIRED for the automated D2 deploy

This migration ships in the D2 release. Before the D2 deploy, Gonzalo sets `MIGRATION_COMMAND_TIMEOUT=0` in variable group `arggonstores-prod`, verifies it, and deletes it right after D2 (back to 900). Follow the set / verify / delete / verify steps in [migrate-before-deploy.md#timeouts](migrate-before-deploy.md#timeouts). If the migration hangs, find it in `pg_stat_activity`, run `pg_cancel_backend(pid)`, and re-run (same section, "If a migration is stuck").

## Ownership rules applied by the backfill

- **Products:** exactly one store with an *active* `StoreProducts` link → Store-owned by it. Several active linkers or none → Platform. Inactive links are not linkers. There is no creator data, so this is the single-linker fallback.
- **Categories:** Store-owned only if all their **active** products are Store-owned by the same store. **Soft-deleted products (`IsActive = false`) are ignored.** So a category whose only other-store product is soft-deleted becomes owned by the store of its active products, which can then rename it. Deleting it is still blocked while the soft-deleted product references it (`FK_Products_Categories`, Restrict). Categories with no active products → Platform.

## Verify

The backfill logs two `NOTICE` lines with the counts per bucket (products: store-owned / platform multi-store / platform unlinked; categories: store-owned / platform mixed / platform empty). Record them in the deploy notes. The backfill is idempotent: re-running it changes nothing.
