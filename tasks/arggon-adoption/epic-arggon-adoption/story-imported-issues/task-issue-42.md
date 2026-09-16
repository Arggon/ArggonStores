---
type: task
status: in_progress
id: task-issue-42
title: "issue #42: Payment redirect: allowlist init_point host before NavigateTo"
assignee: Arggon
branch: feat/task-issue-42
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T20:25:54.161Z"
issue: 42
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-42
---
Follow-up from the #287 code review (security).

The storefront navigates to `paymentPreferenceUrl` (Storefront.razor.cs, `HandlePayNow`) without validating the host. `NavigateTo` is not XSS, but if the API or the Mercado Pago resolver were compromised, the shopper could be redirected to a phishing page.

**Proposal:** defense in depth — validate the host against `mercadopago.com` / `*.mercadopago.com` (and sandbox variants) before `NavigateTo(forceLoad: true)`; otherwise show the recoverable payment-error state.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #42

## Acceptance

- [x] `init_point` host allowlisted (Uri-parsed, scheme+host; `mercadopago.com`, `www.`, `sandbox.`, any `*.mercadopago.com`) before `NavigateTo(forceLoad: true)` in `Storefront.razor.cs` `HandlePayNow`
- [x] Non-allowlisted/invalid URL: no navigation, recoverable `checkoutError` state shown, warning logged, retry button re-enabled
- [x] Happy path unchanged for legit MercadoPago URLs (existing `StorefrontPaymentRedirectTest` still green)
- [x] Unit tests: `PaymentRedirectValidatorTest` (allow/reject matrix incl. `mercadopago.com.evil.io`, `evil.com?u=mercadopago.com`, uppercase host, non-http schemes); bUnit `StorefrontPaymentRedirectHostValidationTest` (lookalike host → error state, no navigation)
- [x] `dotnet build` clean; `tests/ArggonStores.Web.Tests` 840/840 green
### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #106: allowlist por Uri.Host (sin Contains; lookalikes y query-string tricks rechazados), estado de error recuperable con retry, happy path intacto, 840/840 Web.Tests. Nota aceptada en review: se permite http además de https (links sandbox históricos); el gate principal es el host. Hardening futuro opcional: https-only para hosts no-sandbox.
