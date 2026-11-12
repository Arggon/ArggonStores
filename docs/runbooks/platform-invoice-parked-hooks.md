# Parked `NeedsReceptor` platform invoice hooks — ops visibility + resolution (#1266)

**Leaf:** `task-1266-needsreceptor-out-of-window-ops` (flag-on blocker on Legal's authority).
**Flags:** `Billing:PlatformInvoicingEnabled` and `Billing:PlatformInvoiceOpsEnabled` stay **off**
until Gonzalo + contador sign-off. Turning the ops flag on does **not** issue anything.

## When to run this

Any of these means one or more verified subscription charges have **no invoice row** and are
parked (`SubscriptionInvoiceHooks.Status = 3 NeedsReceptor`):

- alert `PlatformInvoiceNeedsReceptorParked` (Warning, once per count change per tick) — the
  worker emits it when `nonData > 0`;
- gauges `platform.invoice.needs_receptor_parked{park_class="ops"}` > 0 or
  `platform.invoice.needs_receptor_oldest_age_hours` growing (meter
  `ArggonStores.Billing.PlatformInvoiceOps`, exported by ServiceDefaults);
- alert `PlatformInvoiceOutsideCbteFchWindow` (Error) — a single hook just parked out-of-window;
- a "no factura" merchant report, or a quarterly reconciliation showing a paid charge with no
  `PlatformSubscriptionInvoices` row.

**Do not** treat `NeedsReceptor` as `Failed` (no ARCA call was made — there is no CAE to find) and
**do not** recover these hooks with manual SQL.

## Two park classes

| Class | Park code | Who resolves it | Action here |
|---|---|---|---|
| **data** | `RECEIVER_CUIT_MISSING` | the **store** (Mi suscripción → "Datos para tu factura") | **none** — the store saving a complete receptor profile re-queues it when inside the window. The admin actions below refuse it (`DATA_PARK_STORE_OWNED`). |
| **ops** | `OUTSIDE_CBTEFCH_WINDOW` (today; any other non-data code) | **ops/admin** | re-date inside the window **or** close as not invoiceable — both audited. |

## Prerequisites

- PlatformAdmin access: Entra account in the PlatformAdmin security group, **PIM-elevated**, and a
  **recent MFA step-up** (`auth_time` within the step-up age; `amr` = mfa/fido/ngcmfa and/or the
  configured ACR). Every route is also rate-limited per admin oid.
- `PlatformAdmin:Enabled=true` and `Billing:PlatformInvoiceOpsEnabled=true` in the target
  environment. When either is off the routes return **404** (hidden surface) — open them with the
  same owner approval that opens the admin surface; no other flag changes.
- Read the hook state from the admin API (below). Do **not** open a prod database session to fix it.

## Visibility (bounded, not log-only)

Get an admin bearer token (Entra, admin audience) and list:

```bash
curl -sS -H "Authorization: Bearer $PLATFORM_ADMIN_TOKEN" \
  "https://<api-host>/api/platform-admin/billing/invoice-hooks/needs-receptor?take=50"
```

Response: aggregates (`totalParked`, `dataParkCount`, `nonDataParkCount`, `limit`, `truncated`,
`oldestCreatedAtUtc`) plus up to **200** hook rows (oldest first). Each row carries `hookId`,
`storeId`, `storeSubscriptionId`, `authorizedPaymentId`, `amountArs`, `errorCode`, `kind`
(`data`/`ops`), `createdAtUtc`, `ageHours`, `invoiceDateOverride`, `outsideWindowNow`,
`hasInvoiceRow`, `canRequeueWithDate`, `canClose`. No receptor CUIT/DNI/name and no fiscal
snapshot is exposed. `truncated=true` means more rows exist than the cap — resolve the oldest first
and re-list.

## Resolution — re-date an out-of-window park (preferred when the invoice is still owed)

Use when `errorCode = OUTSIDE_CBTEFCH_WINDOW`, `kind = ops`, `canRequeueWithDate = true` and the
owed invoice is still legally invoiceable per the contador's item 16 rule (**[NO VERIFICADO]** —
the rule is conservative here: the new date must be an ART business date inside the official
±10-day service window, **not earlier** than the charge's ART date, and **not in the future**).

```bash
curl -sS -X POST -H "Authorization: Bearer $PLATFORM_ADMIN_TOKEN" -H "Content-Type: application/json" \
  -d '{"invoiceDate":"<today, ART: yyyy-MM-dd>","reason":"<why this charge is still invoiceable; cite ticket>"}' \
  "https://<api-host>/api/platform-admin/billing/invoice-hooks/<hookId>/requeue-with-date"
```

Expected: `200` with `{ "hookId", "storeId", "status": "Pending", "invoiceDateOverride":
"<date>", "auditId" }`. The hook is now `Pending` with the override as its `CbteFch` basis; the
**flag-gated worker** claims it on the next tick and issues (this action never calls ARCA). A `400`
means the date/input failed validation; `409` means the hook changed/moved on (`HOOK_NOT_PARKED`,
`DATA_PARK_STORE_OWNED`, `WRONG_PARK_CODE`, `INVOICE_EVIDENCE_PRESENT`,
`LOST_COMPARE_AND_SWAP` — re-list and retry only if still applicable); `404` means unknown hook or
a flag off.

### If the re-dated hook parks again

The worker re-runs the same window/10016 gate on the override. If it parks again (e.g. the date
expired while waiting), fix the ACR/issuer blocker first, then re-date again. Each re-date is a new
audited action.

## Resolution — close as not invoiceable (terminal)

Use only when the invoice is **not owed** (e.g. contador confirms the window passed / charge
written off). The hook is closed with the reason in the audit trail; no fiscal document is created
and nothing is issued later.

```bash
curl -sS -X POST -H "Authorization: Bearer $PLATFORM_ADMIN_TOKEN" -H "Content-Type: application/json" \
  -d '{"reason":"<why no invoice will be issued; cite ticket / contador answer>"}' \
  "https://<api-host>/api/platform-admin/billing/invoice-hooks/<hookId>/close-not-invoiceable"
```

Expected: `200` with `status: "NotInvoiceable"` and `auditId`. `reason` is required (1..512 chars,
control characters stripped), and the action is refused for data parks, for hooks with an invoice
row/fiscal evidence, and for non-parked hooks. **Terminal** — there is no reopen.

## Verification

1. `GET .../needs-receptor` no longer shows the hook (or shows it only if the CAS lost).
2. Hook + audit (read-only SQL):

```sql
SELECT "Id", "StoreId", "Status", "LastErrorCode", "InvoiceDateOverride", "ReceptorRequeuedAt", "UpdatedAt"
FROM "SubscriptionInvoiceHooks" WHERE "Id" = '<hookId>';

SELECT "AtUtc", "ActorOid", "ActorTid", "Action", "ResourceType", "ResourceId", "Reason",
       "BeforeJson"::text, "AfterJson"::text
FROM "PlatformAudits" WHERE "ResourceId" = '<hookId>' ORDER BY "AtUtc" DESC;
```

Expected: `Action = billing.invoice-hook.requeue-with-date` (Status 0 Pending, override set) or
`billing.invoice-hook.close-not-invoiceable` (Status 4), with actor oid/tid and the reason. The
audit row is insert-only; no `PlatformSubscriptionInvoices` row is touched or NULLed by either
action.
3. For a re-date: after the next worker tick with `PlatformInvoicingEnabled=true`, the hook is
`Issued`, the invoice row is `Authorized`, and the CAE/`CbteFch` came from the worker/adaptor —
never from an operator typing a CAE. While the issuance flag is off, a re-dated hook stays
`Pending` (correct: offline phase-1).

## Rollback / incident

- **Re-date before issuance:** re-date again (new audit row) or close; no fiscal fact exists yet.
- **Close applied in error:** do **not** flip the status back by SQL — the close is an audited
  fiscal decision. File an incident and, if the invoice is owed, re-issue through the normal
  worker on a **new** hook/charge path per the contador; a closed hook is never reopened.
- **Anything already issued:** use the credit-note path (`task-974-nc-credit-note-path`), never a
  `NeedsReceptor`/`NotInvoiceable` transition.
- **Migration rollback:** `20261112002853_AddNeedsReceptorOpsResolution1266` Down is refused once a
  `NotInvoiceable` hook or an override exists (55000) — keep the migration and roll back only the
  app; see `docs/runbooks/migrate-before-deploy.md`.
