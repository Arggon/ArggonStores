# Merchant Agreement (draft)

> **Draft — not in force in production.** Framework text only; **subject to review by a licensed Argentine lawyer**. Does not publish or bind until Legal reviews it and publication is approved.
>
> Draft version: `2026-11-02-draft-3`. Last updated: 02/11/2026 (America/Buenos_Aires).
>
> Annex A (data processing terms) is published at `/dpa`.

**This is not legal advice.** A licensed lawyer/contador must confirm scope and wording before publication.

Spanish is authoritative if this translation conflicts with `docs/es-AR/legal/acuerdo-con-el-comercio.md`.

---

## Parties

1. **ArggonStores** (the "Platform"): the SaaS / marketplace provider, identified as the holder of the platform CUIT.
   - **Legal name:** *To be completed before publication.*
   - **CUIT:** *To be completed before publication.*
   - **Legal domicile:** *To be completed before publication.*
   - **Signatory / legal representative:** *To be completed before publication.*
   - **AAIP National Database Registry no.:** *To be completed before publication.*
   - Support channel: see `/contact` (email, WhatsApp and hours will be published when available; Disp. 954/2025 art. 6).

2. **The Merchant** ("El Comercio"): the store that signs up on ArggonStores and accepts this Agreement (and Annex A) at onboarding.
   - The Merchant's tax details (CUIT, legal name, VAT status, etc.) are those the Merchant enters under **My store**. The Platform does not invent them.

---

## 1. Subject matter

This Agreement governs the relationship between ArggonStores and the Merchant for use of the SaaS platform (point of sale, store management, online storefront and marketplace) and the related subscription.

The **Terms** and **Privacy Policy** at `/terms` and `/privacy` form part of the contractual framework insofar as they do not conflict with this Agreement. For personal data of the Merchant's end customers, Annex A at `/dpa` prevails.

---

## 2. Role of the Platform

2.1. ArggonStores connects buyers with stores. The contract of sale for goods is between **the buyer and the Merchant**. ArggonStores is not the seller of those goods.

2.2. Buyer payments for the Merchant's goods settle in the Merchant's **Mercado Pago** account (OAuth authorization / marketplace). **ArggonStores does not custody, collect or settle the proceeds of those sales** and does not take a percentage fee on them (fixed monthly SaaS subscription fee, per the Terms).

2.3. SaaS subscription fees are a separate charge to the Platform's Mercado Pago account.

---

## 3. Personal data — roles (Ley 25.326)

| Dataset | Controller | Processor |
|---|---|---|
| Merchant point-of-sale / customer list (name; optional ID; email; phone; notes) | Merchant | ArggonStores |
| Online-order buyer fields (name, email, phone, shipping address, notes) | Merchant | ArggonStores |
| Point-of-sale sale ↔ customer association | Merchant | ArggonStores |
| Marketplace shopper account (email, name, phone, credentials) and account addresses | ArggonStores | — |
| Store staff / management accounts and SaaS subscription billing | ArggonStores | — |

Details on instructions, security, sub-processors, retention and end of processing are in Annex A (`/dpa`).

---

## 4. Merchant electronic invoicing (ARCA) — delegated model

4.1. When fiscal-authority integration is active, **the Merchant is the issuer**. ArggonStores acts only as technical Representante under the Merchant's ARCA Administrador de Relaciones delegation.

4.2. The Merchant may **revoke** that delegation at any time. ArggonStores will stop issuing once revocation is detected.

4.3. **ArggonStores does not custody the Merchant's private keys** (platform model; Platform-owned certificate).

4.4. Until that integration is available, the point-of-sale ticket **is not a fiscal invoice** (see the user guide on tickets and invoices). This clause will be updated when Merchant electronic issuance is enabled in production.

---

## 5. Acceptance

5.1. The Merchant accepts this Agreement and Annex A actively at onboarding (checkbox + version + timestamp).

5.2. Acceptance is recorded immutably with the version and digital fingerprint (SHA-256) of the accepted text, the language, the role of the accepter, the checkbox-label version, and the server date and time. Whoever accepts this Agreement and Annex A on behalf of the Merchant declares that they have sufficient authority to bind the Merchant.

---

## 6. Term and termination

6.1. This Agreement applies while the Merchant has an active account, and for the retention periods in the Terms / Annex A after suspension or cancellation.

6.2. Cancellation and withdrawal follow the Terms (including the buttons required by Disp. 954/2025 when published in the interface).

---

## 7. Liability (provisional)

7.1. ArggonStores is not liable for fiscal or commercial content the Merchant enters, or for outages of ARCA or Mercado Pago outside the Platform.

7.2. Nothing in this clause 7 limits ArggonStores' legal duties under Ley 25.326 (especially arts. 9, 10 and 25) or liability for wilful misconduct or gross negligence. Any quantitative liability cap for SMEs, and its validity if the Merchant qualifies as a consumer under Ley 24.240, remains subject to review by a licensed lawyer before publication; this draft **does not** set a numeric cap.

---

## 8. Governing law and venue

Unless the live Terms say otherwise, Argentine law and the courts of the Province of Córdoba apply (aligned with `/terms`), without prejudice to non-waivable consumer rights.

---

## Annex

- Annex A — Data processing terms (Ley 25.326 art. 25): `/dpa`
