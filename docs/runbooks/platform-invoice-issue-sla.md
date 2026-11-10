# Platform Factura C issue SLA + outbox ops runbook

**Leaf:** `task-974-worker-issue-sla` / `task-974-followup-outbox-hardening`  
**Flag:** `Billing:PlatformInvoicingEnabled` stays **off** until Gonzalo + contador sign-off.

## Rules (do not waive in code)

1. **Target:** issue Factura C within **T+24h** of the verified charge / hook `CreatedAt` (`Billing:PlatformInvoicingIssueSlaHours`, default 24).
2. **`CbteFch`:** ART business date of the charge/hook instant — **never** MP settlement date, **never** backdated to stay inside the ARCA window.
3. **Window:** services ±10 ART calendar days (`Billing:PlatformInvoicingCbteFchServiceWindowDays`, default 10; Legal research 2026-11-09, contador may tighten). Startup ValidateOnStart rejects values outside 1..10 (never widen above 10). Goods ±5 is not used on this SaaS path.
4. **Outside window:** auto-issue is **blocked**. The worker marks the hook Failed with `OUTSIDE_CBTEFCH_WINDOW` and logs `PlatformInvoiceOutsideCbteFchWindow` (Error). Ops / manual CAE admin (blocked on WSFE adapter + Security) owns recovery — see `task-974-manual-record-cae-admin`.
5. **Gate blocks manual parking:** the CbteFch window check runs **before** `ProcessAsync`, so ManualComprobantesEnLinea hooks outside the window never reach `PendingManual` parking either — they Fail with `OUTSIDE_CBTEFCH_WINDOW` the same way. Do not expect the worker to create a parked manual invoice once the ART date is outside ±N.
6. **Authorized re-claim:** if an invoice row already exists (including Authorized with CAE after a crash before MarkIssued), the window gate is **skipped** so ProcessAsync can converge the hook to Issued. Never park a CAE'd invoice as Failed.
7. **SLA breach:** one cross-tenant sweep logs `PlatformInvoiceSlaBreach` (Warning) for still-Pending hooks older than T+N that are stuck — held claim lease (`UpdatedAt` > now) **or** a live invoice in Requesting/Unknown (not claimable for auto-issue). Treat as the DLQ alert signal for DevOps (App Insights / log alert on that event name). Access/charge is never blocked.

## Terminal fail-closed requeue

Hooks Failed with `ISSUER_NOT_CONFIGURED`, `RECEIVER_CUIT_MISSING`, or `CHARGE_NOT_FOUND` do not self-retry. Ops requeue via `IPlatformSubscriptionInvoiceOutbox.RequeueFailedAsync` lands with `task-974-followup-outbox-hardening` (#1259). `OUTSIDE_CBTEFCH_WINDOW` is **not** requeueable through that path — use the manual CAE / ops runbook once unblocked.

## Crash / Unknown

Cancellation mid-`RequestCae` leaving invoice `Requesting` + hook Pending is owned by `task-974-worker-unknown-reconcile` (externally blocked on homologación). Do not invent FECompConsultar codes here.

## DEFINER store scoping

`platform_subscription_invoice_mark_authorized` store-id / GUC binding is deferred until Data's #1188 (PR #1252) merges — new migrations must sequence after that snapshot. Required before any admin record-CAE endpoint accepts an invoice id.
