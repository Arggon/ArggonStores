# Buyer withdrawal (arrepentimiento) — activation runbook

> Internal operations runbook. **Nothing is activated by this document.** The feature ships dark
> (`Storefront:WithdrawalRequestsEnabled=false`, the WASM flag mirrors it, API answers 404) and stays
> off until the owner approves activation after the gates below. Research-based; not legal advice.

## What the feature does

- Buyer (anonymous, no account): `/arrepentimiento` → order id + purchase email → immediate
  **claim code** and merchant response deadline; status lookup by order + claim code; the 10-day
  window (Ley 24.240 art. 34 / CCyC 1.110) is enforced server-side.
- Merchant: `/inventory/withdrawal-requests` inbox (list, accept, reject with mandatory reason,
  mark refunded). The **Merchant refunds in its own Mercado Pago account**; the platform never
  initiates storefront refunds (per-store model, ADR-0011).
- Reconciliation: the MP webhook (`PaymentReversal.Refunded`) moves the order to `Refunded` and
  restores stock; the public status closes the request. Overdue requests show the Merchant's legal
  identification and the Defensa del Consumidor path (no platform-funded refund).

## Activation gates (all must be true)

- [ ] **Counsel review** of the flow copy, the 10-day start rule and the exemptions text
      (`task-legal-consumer-ecommerce-gates`, draft material only).
- [ ] **Merchant legal identification** available on the storefront: `Stores.LegalName`/`Cuit`/
      `Address` complete for active stores (the escalation block falls back to the store name when
      empty — never invent data).
- [ ] **Merchant notification**: today the request appears in the in-app inbox; the email notice is
      pending transactional SMTP email (#1005). Decide: activate with in-app-only and a banner, or wait for SMTP email.
- [ ] **Support staffing**: someone monitors the inbox and answers within the 72 h operational window
      during business hours (9–18 ART, per `/contact`).
- [ ] **Exemptions**: perishable/personalized products documented for merchants (help center copy is
      in place; per-product attribute is a follow-up).
- [ ] **Acuerdo con el Comercio**: merchant deadline obligation (respond 72 h, refund within 7 days
      of return reception) added to the contract draft, still counsel-pending.

## How to activate

1. Set the API configuration `Storefront__WithdrawalRequestsEnabled=true` in `/opt/arggonstores/env/app.env`
   on the host (or via the Compose deployment workflow). The API exposes it via `/api/config/features`, and the
   WASM boot layers `Features:WithdrawalRequests:Enabled`, which reveals the footer button, the
   order-detail link and the merchant page.
2. Deploy through the normal release path (master → production pipeline). **This feature is part of
   the same release as the pending legal seed migrations** — verify `agreement-versions` expectations
   in the release evidence.
3. Smoke test in production: footer shows `BOTÓN DE ARREPENTIMIENTO`; an eligible order returns a
   claim code; a second request for the same order is idempotent; out-of-window and unpaid orders are
   rejected; the merchant inbox lists the request and accept/reject/refunded work; an overdue request
   (tested with a backdated deadline in staging) shows the escalation block.
4. Rollback: set the flag back to `false` and deploy — the surface disappears and endpoints return
   404; existing requests stay in the database for manual handling.

## Related

- Backend controller: `src/api/ArggonStores.Api/Controllers/WithdrawalController.cs`
- Public feature config: `GET /api/config/features` (`Storefront:WithdrawalRequestsEnabled`)
