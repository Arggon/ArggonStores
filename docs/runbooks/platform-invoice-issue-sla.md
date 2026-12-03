# Platform Factura C issue SLA + outbox ops runbook

**Leaf:** `task-974-worker-issue-sla` / `task-974-followup-outbox-hardening`  
**Flag:** `Billing:PlatformInvoicingEnabled` stays **off** until Gonzalo + contador sign-off.

## Rules (do not waive in code)

1. **Target:** issue Factura C within **T+24h** of the verified charge / hook `CreatedAt` (`Billing:PlatformInvoicingIssueSlaHours`, default 24, valid 1..168).
2. **`CbteFch`:** ART business date of the charge/hook instant via `#1266` `PlatformCbteFchWindow.ToIssueDate` (delegates to `PlatformFacturaCBusinessDate.ToArtDate`) — **never** MP settlement date, **never** UTC `DateOnly.FromDateTime`, **never** backdated to stay inside the ARCA window.
3. **Window:** official service ±10 ART calendar days (`PlatformCbteFchWindow.ServiceWindowDays` / goods ±5). There is no separate `Billing:PlatformInvoicingCbteFchServiceWindowDays` override — one rule, one constant. Legal research 2026-11-09; contador may tighten the shared helper later, never widen above 10.
4. **Outside window:** auto-issue is **blocked**. The worker (and the processor, for 10016 last-authorized resolve) parks the hook **NeedsReceptor** with `OUTSIDE_CBTEFCH_WINDOW` (`PlatformCbteFchWindow.ErrorOutsideCbteFchWindow`) and logs `PlatformInvoiceOutsideCbteFchWindow` (Error). This is **not** Failed. Ops visibility + the audited resolution path (re-date inside the window or close as not-invoiceable) live in
   [`platform-invoice-parked-hooks.md`](platform-invoice-parked-hooks.md) —
   `GET /api/platform-admin/billing/invoice-hooks/needs-receptor` plus the
   `ArggonStores.Billing.PlatformInvoiceOps` gauges/`PlatformInvoiceNeedsReceptorParked` alert.
   Manual CAE recording (blocked on WSFE adapter + Security) remains
   `task-974-manual-record-cae-admin`.
5. **Gate blocks manual parking:** the worker CbteFch window check runs **before** `ProcessAsync` when no invoice row exists, so ManualComprobantesEnLinea hooks outside the window never reach `PendingManual` parking either — they park `NeedsReceptor` the same way.
6. **Authorized re-claim:** if an invoice row already exists (including Authorized with CAE after a crash before MarkIssued), the window gate is **skipped** so ProcessAsync can converge the hook to Issued. Never park a CAE'd invoice as NeedsReceptor or Failed.
7. **SLA breach:** one cross-tenant sweep logs `PlatformInvoiceSlaBreach` (Warning) for still-Pending hooks older than T+N that are stuck — held claim lease (`UpdatedAt` > now) **or** a live invoice in Requesting/Unknown (not claimable for auto-issue). Hooks this worker currently holds (just claimed this tick) are excluded. `NeedsReceptor` / parked hooks are not Pending and are **not** counted as SLA breaches. Treat the event name as the DLQ alert signal for DevOps (App Insights / log alert on that event name; IaC is a DevOps follow-up). Access/charge is never blocked.

## Failed hooks after #1259 (merged)

#1259 **merged** and removed `RequeueFailedAsync`. There is **no** ops requeue hatch and **no** manual SQL. Legacy `RECEIVER_CUIT_MISSING` hooks were backfilled to NeedsReceptor (migration `20261110013000`). Other Failed hooks stay Failed. Receptor promotion (`NeedsReceptor` → `Pending` when back inside the window) or the manual CAE runbook covers recovery. The deploy-window read-backs that used to live in `migrate-before-deploy.md` were retired with the Azure deployment; the gate scans live in `SelfSignupGateConfigTests` and `scripts/tests/deploy-gates-yaml.test.sh`.

## Crash / Unknown

Cancellation mid-`RequestCae` leaving invoice `Requesting` + hook Pending is owned by `task-974-worker-unknown-reconcile` (externally blocked on homologación). Do not invent FECompConsultar codes here.

## DEFINER store scoping

`platform_subscription_invoice_mark_authorized` store-id / GUC binding is deferred until Data's #1188 (PR #1252) merges — new migrations must sequence after that snapshot. Required before any admin record-CAE endpoint accepts an invoice id.
