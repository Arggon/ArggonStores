# #1074 — Audit already auto-claimed guest orders (read-only)

**READ-ONLY.** Do **not** run against production without Gonzalo / DevOps approval.
Security prepared the script; it does not connect to any real or prod database from agent boxes.

## Operator rules (required)

- Run with a **read-only DB role** (SELECT-only grants). Do **not** use `arggon_app`, the
  table owner, or any role that can `UPDATE` / `DELETE` / migrate.
- **Every listed row must be reviewed by hand** before any remediation or notification.
  Aggregate counts alone are not enough to unclaim or contact anyone.
- **Emails in the default listing are masked** (`v***@example.com`). Full addresses are
  PII: they appear only with an explicit opt-in (`-v show_full_email=1`) and must **not**
  be exported, pasted into tickets, or shared outside the approved operators.

## What was wrong

From #1045 / hotfix #1046 / back-merge #1053:

- `CustomerAccountService.RegisterAsync` called `GetLatestUnclaimedByEmailAsync(normalizedEmail)` and
  `guestOrder?.SetCustomer(customer.Id)` in the same `SaveChanges` as account creation.
- Match was `EcommerceOrders.CustomerEmail == normalizedEmail` and `CustomerId IS NULL`,
  ordered by `CreatedAt DESC`, **no store filter** (design D7 — cross-store).
- Registration email was `Trim().ToLowerInvariant()`; order email at write was `Trim()` only
  (case mismatch could skip a claim).
- There is **no** `EmailVerified` / claim marker / audit row. `SetCustomer` only sets `CustomerId`
  and does **not** bump `UpdatedAt`.

## Vulnerable window (evidence)

| Bound | Instant (UTC) | America/Buenos_Aires | Evidence |
| --- | --- | --- | --- |
| Feature on `master` | 2026-09-05 18:56:59Z | 2026-09-05 15:56 ART | Merge of release #256 (`71578e27`), carries #253 customer accounts |
| Customers schema | migration `20260904130853_AddCustomerAccounts` | — | Introduced with #253 |
| Hotfix on `master` | 2026-10-29 19:50:09Z | 2026-10-29 16:50 ART | Merge #1046 (`98347908`) |
| Hotfix in prod | deploy finished 2026-10-29 21:06:11Z; ACA revision `api--0000023` created 2026-10-29 21:01:24Z | 2026-10-29 18:06 / 18:01 ART | ADO build [803](https://dev.azure.com/ArggonStores/c860ae91-1952-4d9b-86b0-18e4457b370a/_build/results?buildId=803) (manual master deploy) |

ADO `Arggon.ArggonStores` master build history only goes back to mid-October 2026, so the **first** prod deploy of #253/#256 is not visible there (likely still on the old GitHub Actions deploy path). Conservative audit window:

- `:window_start` = `2026-09-04T00:00:00Z` (migration / feature day)
- `:window_end`   = `2026-10-29T21:06:11Z` (hotfix deploy finished)

## Prior prod signal (do not treat as this script)

On 2026-10-29 (~18:52Z), before the hotfix deploy, Gonzalo ran a read-only aggregate (relayed on #1045):
0 customers with a claimed order, 0 claimed orders, 0 customers spanning more than one store.
That closed the informal follow-up; #1074 still asks Security for this formal SELECT script and remediation plan.

## Heuristic (upper bound)

A register-time auto-claim looks like:

1. `EcommerceOrders.CustomerId` is set (FK → `Customers`).
2. Order email matches customer email under the claim’s comparison
   (`lower(trim(order.CustomerEmail)) = lower(trim(customer.Email))`, and preferably exact
   equality to the normalized customer email — required for the old `==` lookup to hit).
3. `order.CreatedAt < customer.CreatedAt` — guest order existed before the account
   (logged-in checkout stamps `CustomerId` at create time, so those orders are
   `CreatedAt >= customer.CreatedAt`).
4. `customer.CreatedAt` falls inside the vulnerable window (claim ran in the same
   `SaveChanges` as registration).

Matching always uses the **full** normalized emails in `WHERE`. Only the listing columns
`order_customer_email` / `customer_account_email` are masked by default.

There is no verified-email column; the script reports that explicitly.

False positives possible if some other code path ever linked a pre-existing guest order the
same way (none known after #1046). False negatives possible if claim and clocks somehow
inverted `CreatedAt` (not expected).

## Files

| File | Purpose |
| --- | --- |
| `audit-readonly.sql` | SELECT-only listing + per-store counts. `BEGIN TRANSACTION READ ONLY` … `ROLLBACK`. Emails masked unless `show_full_email=1`. |
| `remediation-unclaim.DRAFT.sql` | **DO NOT RUN** without Gonzalo’s OK. Draft `CustomerId = NULL` for listed ids. Hard-blocked. |

## How to run (after approval)

Masked (default — preferred):

```bash
psql -v ON_ERROR_STOP=1 \
  -v window_start='2026-09-04T00:00:00Z' \
  -v window_end='2026-10-29T21:06:11Z' \
  "$READONLY_DATABASE_URL" \
  -f scripts/audits/1074-guest-order-auto-claim/audit-readonly.sql
```

Full emails (PII opt-in — do not export or share):

```bash
psql -v ON_ERROR_STOP=1 \
  -v window_start='2026-09-04T00:00:00Z' \
  -v window_end='2026-10-29T21:06:11Z' \
  -v show_full_email=1 \
  "$READONLY_DATABASE_URL" \
  -f scripts/audits/1074-guest-order-auto-claim/audit-readonly.sql
```

Use a read-only role. Prefer a replica / Cloud Shell with audited access.

## Remediation options (approval required)

1. **No rows** — document and close; notify merchants only if policy requires.
2. **Unclaim** — set `CustomerId` NULL on **hand-reviewed** confirmed mis-claims (draft SQL).
   Does not delete orders or PII snapshots on the order row. Customer can still see nothing
   for those orders afterward; consider merchant/customer notification.
3. **Contact** — if a real account takeover is confirmed, force password reset / lock the
   attacker account and notify the email owner out of band.

Do not run remediation from this agent environment.
