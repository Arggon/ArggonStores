# Parked `NeedsReceptor` platform invoice hooks — ops visibility + resolution (#1266)

**Leaf:** `task-1266-needsreceptor-out-of-window-ops` (flag-on blocker on Legal's authority).
**Flags:** `Billing:PlatformInvoicingEnabled` and `Billing:PlatformInvoiceOpsEnabled` stay **off**
until Gonzalo + contador sign-off. Turning the ops flag on does **not** issue anything.

> **Flag-on condition (binding).** Do **not** enable `Billing:PlatformInvoiceOpsEnabled` while
> `Billing:PlatformInvoicingEnabled` is **off**. A re-date moves the hook from `Status = 3`
> (`NeedsReceptor`, visible in this list/alert) to `Pending` + override; with invoicing off the
> worker early-returns, so the hook leaves the parked list/alert and sits `Pending` with no issue
> path and no ops visibility. Enable the two flags together in one approved flag-on window, or keep
> the ops flag off. This is a documented condition only — #1266 adds no code behavior for it.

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
  configured ACR). The read route is rate-limited **per client IP**
  (`RateLimitPolicies.AuthenticatedApi`); only the write routes are budgeted **per admin oid** by
  `PlatformAdminWriteRateLimitMiddleware`.
- `PlatformAdmin:Enabled=true` and `Billing:PlatformInvoiceOpsEnabled=true` in the target
  environment (but see the flag-on condition above before enabling the ops flag). When either is
  off the routes return **404** (hidden surface) — open them with the same owner approval that
  opens the admin surface; no other flag changes.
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
"<date>", "auditId" }`. The hook is now `Pending` with the override as its intended `CbteFch` basis.
What happens next depends on the issuer's issuing mode:

- **`AutomatedRece`:** the flag-gated worker claims it on a later tick and issues with the override
  as the `CbteFch` basis (this action never calls ARCA; never type a CAE).
- **`ManualComprobantesEnLinea`:** the worker parks a `PendingManual` invoice, and
  **`InvoiceDateOverride` is NOT propagated to the invoice `CbteFch`** — `ParkManualAsync` has no
  `CbteFch` at all (the comprobante is issued later in Comprobantes en línea and the CAE is recorded
  through the admin record-CAE path, currently blocked). So in manual mode a re-date does **not**
  by itself place the invoice inside ARCA's window; it only re-queues the hook. Override propagation
  in manual mode is a **pre-flag-on follow-up** (Lead files it).

A `400` means the date/input failed validation; `409` means the hook changed/moved on
(`HOOK_NOT_PARKED`, `DATA_PARK_STORE_OWNED`, `WRONG_PARK_CODE`, `INVOICE_EVIDENCE_PRESENT`,
`LOST_COMPARE_AND_SWAP` — re-list and retry only if still applicable); `404` means unknown hook or
a flag off.

### If the re-dated hook parks again

Only possible when the worker re-parks it, i.e. the list/DB shows `Status = 3` again (the override
expired before issuance, or a data-block appeared). In that case fix the ACR/issuer blocker first,
then re-date again — each re-date is a new audited action. If the hook shows `Pending` instead, no
resolution action applies (both CAS on `Status = 3` and return `409 HOOK_NOT_PARKED`); see
**Rollback / incident**.

## Resolution — close as not invoiceable (terminal)

Close **only** when there is **no-invoice-owed evidence for that specific charge**, for example:

- the charge was **refunded / voided / charged back before any Factura C was issued** (no invoice
  is owed), or
- a **duplicate comprobante** already covers the charge (one charge never gets two comprobantes), or
- the service was **never rendered and the charge was not kept**, or
- a **contador-written determination for that charge** states no invoice is owed.

The required `reason` must cite the evidence **and** a ticket/contador reference. A terminal close
needs **two-person approval** (requester + reviewer both recorded in the ticket/audit trail).
**"Window passed" alone is NOT a reason**: a kept, rendered, unrefunded charge still owes the
Factura C — that case goes to a late issue/escalation path (re-date while still inside the window;
otherwise manual/late-issue escalation), never close. The close writes the reason to the insert-only
audit trail; no fiscal document is created and nothing is issued later.

```bash
curl -sS -X POST -H "Authorization: Bearer $PLATFORM_ADMIN_TOKEN" -H "Content-Type: application/json" \
  -d '{"reason":"<no-invoice-owed evidence + ticket/contador ref + two-person approval>"}' \
  "https://<api-host>/api/platform-admin/billing/invoice-hooks/<hookId>/close-not-invoiceable"
```

Expected: `200` with `status: "NotInvoiceable"` and `auditId`. `reason` is required (1..512 chars,
control characters stripped), and the action is refused for data parks, for hooks with an invoice
row/fiscal evidence, and for non-parked hooks. **Terminal — there is no reopen.**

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
3. For a re-date, the outcome depends on the issuing mode (see above):
   - `AutomatedRece`: after a worker tick with `PlatformInvoicingEnabled=true`, the hook is
     `Issued`, the invoice `Authorized`, and the `CbteFch`/CAE came from the worker/adaptor — never
     from an operator typing a CAE.
   - `ManualComprobantesEnLinea`: the hook stays `Pending` with a `PendingManual` invoice that has
     **no `CbteFch`**; the override is not propagated. Do not report the invoice as fixed by the
     re-date alone.
   While the issuance flag is off, a re-dated hook stays `Pending` (offline phase-1) and drops out
   of the Status-3 list/alert — see the flag-on condition at the top.

## Rollback / incident

- **Mistaken re-date:** after a successful re-date the hook is `Pending`, so both resolution actions
  CAS on `Status = 3` and return `409 HOOK_NOT_PARKED`. Do **not** retry the API and do **not** edit
  the status by SQL. There is no reopen and no second-hook path: `AuthorizedPaymentId` is unique on
  `SubscriptionInvoiceHooks` across **all** statuses (`UQ_SubscriptionInvoiceHooks_AuthorizedPaymentId`),
  so a new hook/charge path for the same authorized payment does not exist. Escalate as a supervised
  incident: Gonzalo + contador in writing, two-person approval, then either the manual CAE /
  late-issue decision for a charge that is still owed (per the blocked manual-CAE admin leaf) or an
  incident data fix explicitly authorized by both. Audited reopen/cancel is a follow-up leaf (Lead
  files it); it is not available today.
- **Mistaken close:** same rules — it is `NotInvoiceable`, both actions return `409`, there is no
  reopen. File an incident with Gonzalo + contador and two-person approval; if the invoice is still
  owed the only supported route is the supervised late-issue/manual-CAE decision above, never a
  status flip or a duplicate hook.
- **Anything already issued:** use the credit-note path (`task-974-nc-credit-note-path`), never a
  `NeedsReceptor`/`NotInvoiceable` transition.
- **Migration rollback:** `20261112002853_AddNeedsReceptorOpsResolution1266` Down is refused once a
  `NotInvoiceable` hook or an audit override exists (Postgres `55000`) — keep the migration and roll
  back only the app (the read-back runbook that carried the Down procedure was retired with the
  Azure deployment).
