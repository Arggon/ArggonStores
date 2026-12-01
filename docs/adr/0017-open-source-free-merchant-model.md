# ADR-0017: Open-source dual-licensing (AGPL-3.0 + Commercial) and free-for-merchants production model

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gonzalo (Product Owner)
- **Scope:** Licensing, merchant pricing model, public repository governance, and monetization pillars.
- **Supersedes:** ADR-0011 and ADR-0012 for **merchant (store) billing** (`Billing:SubscriptionsEnabled` remains `false` for merchants).
- **Related:** ADR-0010 (catalog ownership & manufacturer/distributor chain), ADR-0014 (product images), ADR-0018 (self-hosted cloud federation).

## Context

ADR-0011 introduced fixed monthly ARS subscription bands (`B0`–`B4`) after a 3-month trial for stores, paired with ADR-0012 (platform Factura C invoicing and Monotributo tripwires) and Ley 24.240 subscription cancellation/refund workflows. In Argentina's neighborhood grocery and convenience-store segment, a mandatory recurring monthly SaaS fee creates significant adoption friction while requiring disproportionate legal, fiscal, and dunning overhead before network scale exists.

Meanwhile, ArggonStores' durable strategic asset is its **unified retail network** (POS + online storefront + neighborhood marketplace + shared master catalog in ADR-0010).

## Decision

1. **Free in production for participating stores:**
   - Stores using the official hosted cloud (`arggonstores.com`) pay **0 ARS/month** and **0% per-sale platform commission**.
   - `Billing:SubscriptionsEnabled` remains `false` for merchants across environments.
   - Public pages (`/marketplace`, `/marketplace/start-selling`, `/marketplace/planes`, `/marketplace/create-store`) reflect the free-for-merchants and open-source model.
2. **Open-source dual licensing (`AGPL-3.0` + Commercial License + CLA):**
   - The repository is licensed under **GNU AGPL-3.0** (`LICENSE`), protecting against closed-source SaaS/marketplace forks without disclosure.
   - Organizations needing proprietary modifications, white-label/OEM deployments, disconnected commercial forks, or SLA support purchase a **Commercial License** (`COMMERCIAL-LICENSE.md`).
   - External contributors sign `CLA.md` (enforced via `.github/workflows/cla.yml`) to preserve dual-licensing rights.
   - Brand assets remain protected under `TRADEMARKS.md`.
3. **Zero-merchant-fee monetization pillars:**
   - **Payment gateway partner/referral rebates** (e.g., Mercado Pago Partner, MODO, Nave, Payway, Getnet) with zero surcharge to merchants and zero custody of merchant funds.
   - **Commercial / white-label / OEM licenses** under dual licensing.
   - **Corporate sponsorships & enterprise support** (custom funding link via `.github/FUNDING.yml` and direct agreements; GitHub Sponsors via Stripe is not available for Argentina accounts).
   - **POS hardware & logistics partner programs** (ESC/POS thermal printers, barcode scanners, scales, local couriers).
   - **B2B Distributors & CPG Brands (ADR-0010):** live price lists, 1-click B2B restock ordering, co-funded marketplace promotions, and strictly aggregated/anonymized market insights. Existing `Application/Billing/` and `Infrastructure/Billing/` code is retained (gated off for merchants) for future reuse on B2B distributor/brand invoicing.
4. **Full GitHub Open Source platform leverage:**
   - Free public GitHub Actions CI (`.github/workflows/ci.yml`), GHCR multi-arch container publishing with Build Provenance Attestations (`.github/workflows/release.yml`), CodeQL SAST (`.github/workflows/codeql.yml`), OpenSSF Scorecard (`.github/workflows/scorecard.yml`), Dependabot (`.github/dependabot.yml`), custom funding links (`.github/FUNDING.yml`), GitHub Codespaces (`.devcontainer/devcontainer.json`), GitHub Discussions, Rulesets, and Private Vulnerability Reporting (`SECURITY.md`).

## Consequences

- Removes the #1 adoption barrier for small retail stores and eliminates merchant dunning/subscription-arrepentimiento operational drag.
- Preserves existing billing domain/infrastructure cleanly behind `Billing:SubscriptionsEnabled = false` so no migration history is broken and B2B monetization can reuse it later.
- Requires cost discipline on the official cloud (Cloudflare CDN caching on immutable `/api/product-images/{id}`, Fair Use guardrails, and future R2 migration when DB image storage grows) plus natural compute offload via federated self-hosting (ADR-0018).
