---
type: task
status: todo
id: task-issue-42
title: "issue #42: Payment redirect: allowlist init_point host before NavigateTo"
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
issue: 42
---
Follow-up from the #287 code review (security).

The storefront navigates to `paymentPreferenceUrl` (Storefront.razor.cs, `HandlePayNow`) without validating the host. `NavigateTo` is not XSS, but if the API or the Mercado Pago resolver were compromised, the shopper could be redirected to a phishing page.

**Proposal:** defense in depth — validate the host against `mercadopago.com` / `*.mercadopago.com` (and sandbox variants) before `NavigateTo(forceLoad: true)`; otherwise show the recoverable payment-error state.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #42
