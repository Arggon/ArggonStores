# #757 — Read-only prod dry run (StockMovement double-count)

> **Historical (2026-11).** The production database moved to Chile Central (ADR-0013); the
> server/host values below are the pre-cutover ones. Current prod DB operations follow
> [`postgres-chile-migration.md`](postgres-chile-migration.md).

> **Gate:** do **not** run this against prod until Gonzalo gives an explicit OK through
> Agent Lead. This page is the copy-paste path for that **read-only** dry run only.
> The companion write (`757-stock-movement-double-count.backfill.sql`) is a **separate**
> step and needs another OK. Default delete option is **Option 1** (delete sale-side
> `Ecommerce Order {token}` duplicates; keep reservation rows) unless Gonzalo picks
> Option 2 or 3 on [#757](https://github.com/Arggon/ArggonStores/issues/757).

Board: [`task-757-historical-backfill`](../../ArggonManager/qa-hardening/epic-qa-hardening/story-qa-bug-hunt/task-757-historical-backfill.md)
· parent bug [`bug-stock-movement-double-count`](../../ArggonManager/qa-hardening/epic-qa-hardening/story-qa-bug-hunt/bug-stock-movement-double-count.md).
Scripts (on `dev`):

- `scripts/ArggonStores.DbScripts/sql/757-stock-movement-double-count.dry-run.sql` — **READ ONLY**
- `scripts/ArggonStores.DbScripts/sql/757-stock-movement-double-count.backfill.sql` — writes only after a manual `COMMIT` (not this runbook)

Related Data gate (do not conflate scripts): [#782](https://github.com/Arggon/ArggonStores/issues/782).

## What this dry run does

- `BEGIN TRANSACTION READ ONLY` … `ROLLBACK` — no writes, even if you forget `ROLLBACK`.
- Safe with `psql -f` (unlike the backfill, which must use interactive `\i`).
- Reports **ids and counts only**. Order tokens appear in the optional row listings;
  **do not** paste those listings into chat, tickets, or email — send the summary
  sections only (below).

## 0. Prerequisites

- [ ] Gonzalo's OK for a **prod read-only** dry run (date / via Agent Lead): ________
- [ ] You are signed into Azure Cloud Shell (or a trusted box) as an identity that is a
      **Microsoft Entra admin** on the prod Flexible Server (same class as
      [`migrate-before-deploy.md`](migrate-before-deploy.md)). Typical admins today:
      `api_identity-zte5gyclyjcfe`, `db_scripts_identity-zte5gyclyjcfe`, and the deploy
      principal. Check:
      `az postgres flexible-server microsoft-entra-admin list -g ArggonStoresProd -s postgres-zte5gyclyjcfe`
- [ ] `psql` is available (`sudo apt-get install -y postgresql-client` in Cloud Shell if needed)
- [ ] The forward fix [#767](https://github.com/Arggon/ArggonStores/pull/767) (and
      [#870](https://github.com/Arggon/ArggonStores/pull/870)) is **deployed to the
      environment you are measuring**, so new paid orders no longer double-write.
      If the fix is not live yet, stop — a prod dry run before deploy only measures a
      moving target.

Prod naming (from deploy scripts / migrate runbook; placeholders if your env differs):

| Piece | Prod value |
|---|---|
| Resource group | `ArggonStoresProd` |
| Flexible Server | `postgres-zte5gyclyjcfe` |
| Host | `postgres-zte5gyclyjcfe.postgres.database.azure.com` |
| Database | `stores` |
| Auth | Microsoft Entra only (password auth off) |

## 1. Sign in (Entra access token → `PGPASSWORD`)

```bash
az account show -o table   # confirm the right subscription
export PGHOST='postgres-zte5gyclyjcfe.postgres.database.azure.com'
export PGPORT='5432'
export PGDATABASE='stores'
export PGSSLMODE='require'

# Fresh Entra token for Azure Database for PostgreSQL (expires ~1h).
export PGPASSWORD="$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)"
# Never echo PGPASSWORD; never put it on argv; never commit it.

# Postgres username = the Entra admin principalName whose objectId matches this token's oid.
OID="$(cut -d. -f2 <<<"$PGPASSWORD" | tr '_-' '/+' | {
  b="$(cat)"; while [ $(( ${#b} % 4 )) -ne 0 ]; do b="$b="; done; printf '%s' "$b"
} | base64 -d 2>/dev/null | jq -r '.oid // empty')"
export PGUSER="$(az postgres flexible-server microsoft-entra-admin list \
  -g ArggonStoresProd -s postgres-zte5gyclyjcfe \
  --query "[?objectId=='$OID'].principalName | [0]" -o tsv)"
echo "Signing in as: $PGUSER"   # principal name only — safe to show

# Sanity (read-only): must show database = stores
psql -v ON_ERROR_STOP=1 -c "SELECT current_database(), current_user, now();"
```

If `PGUSER` is empty, your identity is not an Entra admin on that server — stop and
elevate / use an allowed principal. Do **not** fall back to a password.

## 2. Get the dry-run script

From a trusted checkout of `dev` (or the commit Gonzalo named):

```bash
# Option A — raw from GitHub (replace <sha> with origin/dev tip or the signed-off PR head)
curl -fsSL -o 757-stock-movement-double-count.dry-run.sql \
  "https://raw.githubusercontent.com/Arggon/ArggonStores/<sha>/scripts/ArggonStores.DbScripts/sql/757-stock-movement-double-count.dry-run.sql"

# Option B — upload / paste the file into Cloud Shell (Cloud Shell "Upload/Download files")
# Path on a full clone:
#   scripts/ArggonStores.DbScripts/sql/757-stock-movement-double-count.dry-run.sql
```

Confirm the header says `BEGIN TRANSACTION READ ONLY` and ends with `ROLLBACK`.

## 3. Pick `store_id` and `cutoff` (read-only)

### `store_id`

One store per run. List stores (ids + slug only — no personal data):

```bash
psql -v ON_ERROR_STOP=1 -c \
  'SELECT "Id", "Slug" FROM "Stores" ORDER BY "Slug";'
```

Run once per store you care about (or every store). A loop for every store is fine for
the dry run because it is read-only:

```bash
# after setting CUTOFF (next section)
for s in $(psql -At -c 'SELECT "Id" FROM "Stores" ORDER BY "Id"'); do
  echo "===== store $s ====="
  psql -v ON_ERROR_STOP=1 -v store_id="$s" -v cutoff="$CUTOFF" \
    -f 757-stock-movement-double-count.dry-run.sql \
    | tee "757-dry-run-${s}.out"
done
```

### `cutoff`

`cutoff` must be the **UTC deploy time of the #767 forward fix on this environment**
(when new code stopped writing the duplicate sale row). Only rows with
`CreatedAt < cutoff` are considered.

How to choose it:

1. Prefer the Azure Container Apps / deploy pipeline finish time of the release that
   first contained [#767](https://github.com/Arggon/ArggonStores/pull/767)
   (`5bf9bf03`, merged 2026-10-23T12:44:17Z) onto **prod**.
2. If you only know the merge day and the release window, use the **end** of that
   deploy window in UTC (slightly late is safer than early: early would leave
   post-fix duplicates out of the report).
3. Example shape (replace with the real deploy instant):

```bash
export CUTOFF='2026-10-30T12:00:00Z'   # EXAMPLE ONLY — replace with prod #767 deploy time
```

Missing `store_id` or `cutoff` makes the script fail non-zero (exit 3 under
non-interactive `psql`).

## 4. Run (read-only)

```bash
psql -v ON_ERROR_STOP=1 \
  -v store_id="$STORE_ID" \
  -v cutoff="$CUTOFF" \
  -f 757-stock-movement-double-count.dry-run.sql
```

You should see section banners:

- `=== option1_rows_to_delete ===` — **do not send this block back** (contains order tokens)
- `=== option1_summary ===` — **send this**
- `=== option1_stock_deltas ===` — **send this** (`store_inventories_stock_delta` is always 0)
- `=== option1_after_if_applied ===` — **send this** (before/after outbound counts)
- `=== option1_skipped_mismatch_groups ===` — send **row counts only**, or the whole
  block only if Gonzalo asked for a spot-check (tokens present)
- `=== option2_rows_to_delete ===` — **do not send** (tokens)
- `=== option2_summary ===` — **send this**
- then `ROLLBACK`

Re-running with the same `store_id` + `cutoff` must yield the same summaries
(idempotent; no writes).

## 5. Exactly what to send back

Paste to Agent Lead (who relays to Data). **Summary rows only** — no
`option*_rows_to_delete` dumps, no order tokens, no emails, no names:

```text
#757 prod dry-run (READ ONLY)
env: prod / stores @ postgres-zte5gyclyjcfe
cutoff: <ISO-8601 Z>
store_id: <uuid>   (repeat block per store, or attach one block per store)

option1_summary:
  duplicate_rows=…
  overcounted_units=…
  orders=…
  first_seen=…
  last_seen=…

option1_stock_deltas:
  store_inventories_stock_delta=0
  movement_history_outbound_units_removed=…

option1_after_if_applied:
  outbound_rows_before=…
  outbound_units_before=…
  rows_that_would_be_deleted=…
  units_that_would_be_removed=…
  outbound_rows_after=…
  outbound_units_after=…
  after_duplicate_rows=0
  after_overcounted_units=0

option1_skipped_mismatch_groups: count=…   (0 is fine)

option2_summary:
  duplicate_rows=…
  overcounted_units=…
  orders=…
  first_seen=…
  last_seen=…

Gonzalo option (still needed for any write): 1 (default) / 2 / 3
```

## 6. Rollback / verification plan (later backfill — **not** this dry run)

The write script needs a **separate** Gonzalo OK. It applies **Option 1** only today
(interactive `\i`, never `psql -f`; transaction left open for manual `COMMIT` /
`ROLLBACK`). Plan (kept in sync with the SQL header):

1. **Before write:** re-run this dry run; record `option1_summary` per store.
2. **Backup:** backfill inserts every deleted row into `StockMovements_757_backup`
   (`LIKE "StockMovements"` + `BackfilledAt`) before deleting from live.
3. **Apply (Option 1):** interactive session → `\i …backfill.sql` → compare
   `deleted_rows` to the dry-run summary → `COMMIT;` or `ROLLBACK;`.
4. **Verify:**
   - Re-run the dry run for the same `store_id` + `cutoff` → expect
     `duplicate_rows = 0` under option 1.
   - Spot-check stock-movement report: net outbound for a sample paid reserved order
     equals quantity.
   - `StoreInventories.Stock` is **unchanged** by the backfill (stock was never wrong).
5. **Restore (if needed), per store:**

```sql
INSERT INTO "StockMovements" ("Id","ProductId","StoreId","Quantity","Type","CreatedAt","UserId","Notes")
SELECT "Id","ProductId","StoreId","Quantity","Type","CreatedAt","UserId","Notes"
FROM "StockMovements_757_backup" WHERE "StoreId" = '<store uuid>'
ON CONFLICT ("Id") DO NOTHING;
```

6. **Drop plan:** keep `StockMovements_757_backup` ≥ 30 days after the last store is
   backfilled; record the drop date on `bug-stock-movement-double-count`; then
   `DROP TABLE IF EXISTS "StockMovements_757_backup";`

Option 2 (keep sale, delete reservation) needs a **separate** backfill script if
Gonzalo picks it — this dry run only reports option-2 counts. Option 3 = no write.

## 7. What this runbook does **not** authorize

- Any `COMMIT` of the backfill
- Running against prod without Gonzalo's OK
- Pasting row-level listings (order tokens) into chat
- Enabling unrelated prod flags (e.g. operational purge)
- [#782](https://github.com/Arggon/ArggonStores/issues/782) payment-id unique index work
