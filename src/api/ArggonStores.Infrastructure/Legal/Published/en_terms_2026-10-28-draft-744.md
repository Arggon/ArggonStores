# Merchant Agreement (draft)

> **Draft — not in force in production.** Framework text only; **subject to review by a licensed Argentine lawyer**. Does not publish or bind until Legal reviews it and Gonzalo expressly approves.
>
> Draft version: `2026-10-28-draft-744`. Last updated: 28/10/2026 (America/Buenos_Aires).
>
> The DPA is [Annex A — Data processing terms](data-processing-annex.md).

**This is not legal advice.** A licensed lawyer/contador must confirm scope and wording before publication.

Spanish is authoritative if this translation conflicts with `docs/es-AR/legal/acuerdo-con-el-comercio.md`.

---

## Parties

1. **ArggonStores** (the "Platform"): the SaaS / marketplace provider, identified as the holder of the platform CUIT.
   - **Legal name:** *TODO (CUIT holder, #739/#741) — to be completed before publication.*
   - **CUIT:** *TODO (CUIT holder, #739/#741) — to be completed before publication.*
   - **Legal domicile:** *TODO (CUIT holder, #739/#741) — to be completed before publication.*
   - **Signatory / legal representative:** *TODO (CUIT holder, #739/#741) — to be completed before publication.*
   - **AAIP National Database Registry no.:** *TODO (CUIT holder, #739/#741) — to be completed before publication.*
   - Support channel: see `/contact` (email, WhatsApp and hours will be published when available; Disp. 954/2025 art. 6).

2. **The Merchant** ("El Comercio"): the store that signs up on ArggonStores and accepts this Agreement (and Annex A) at onboarding.
   - The Merchant's tax details (CUIT, legal name, VAT status, etc.) are those the Merchant enters under **My store**. The Platform does not invent them.

---

## 1. Subject matter

This Agreement governs the relationship between ArggonStores and the Merchant for use of the SaaS platform (POS, store management, storefront and marketplace) and the related subscription.

The **Terms** and **Privacy Policy** at `/terms` and `/privacy` form part of the contractual framework insofar as they do not conflict with this Agreement. For personal data of the Merchant's end customers, [Annex A](data-processing-annex.md) prevails.

---

## 2. Role of the Platform

2.1. ArggonStores connects buyers with stores. The contract of sale for goods is between **the buyer and the Merchant**. ArggonStores is not the seller of those goods.

2.2. Buyer payments for the Merchant's goods settle in the Merchant's **Mercado Pago** account (OAuth / marketplace). **ArggonStores does not custody, collect or settle the proceeds of those sales** and does not take a percentage fee on them (fixed monthly SaaS subscription fee, per the Terms).

2.3. SaaS subscription fees are a separate charge to the Platform's Mercado Pago account.

---

## 3. Personal data — roles (Ley 25.326)

| Dataset | Controller | Processor | Code evidence (`dev`) |
|---|---|---|---|
| Merchant POS / Clientes list (`StoreCustomer`) | Merchant | ArggonStores | `Domain/Entities/StoreCustomer.cs` |
| Storefront order buyer fields (`EcommerceOrder`) | Merchant | ArggonStores | `Domain/Entities/EcommerceOrder.cs` |
| POS sale ↔ customer link (`Sale.CustomerId` / `CustomerName`) | Merchant | ArggonStores | `Domain/Entities/Sale.cs` |
| Marketplace shopper account (`Customer` + `CustomerAddress`) | ArggonStores | — | `Customer.cs`, `CustomerAddress.cs` |
| Store staff / Manager accounts and SaaS subscription billing | ArggonStores | — | store users; MP preapproval charges |

Details on instructions, security, sub-processors, retention and end of processing are in [Annex A](data-processing-annex.md).

---

## 4. Merchant electronic invoicing (ARCA) — delegated model

4.1. When ARCA integration exists (#739+), **the Merchant is the issuer**. ArggonStores acts only as technical Representante under the Merchant's ARCA Administrador de Relaciones delegation.

4.2. The Merchant may **revoke** that delegation at any time. ArggonStores will stop issuing once revocation is detected.

4.3. **ArggonStores does not custody the Merchant's private keys** (ADR-0009: platform model; Platform-owned certificate).

4.4. Until integration ships, the POS ticket **is not a fiscal invoice**. TODO: update when #739/#772 (or related) ship.

---

## 5. Acceptance

5.1. The Merchant accepts this Agreement and Annex A actively at onboarding (checkbox + version + timestamp), per #744.

5.2. Acceptance is persisted append-only (`MerchantAgreementAcceptances`) with version, SHA-256 of the published text, locale, accepter role, checkbox-label version and a server UTC timestamp (#1004 / #1009). **TODO (lawyer):** state that the Manager who accepts (signup or re-acceptance) declares authority to bind the Merchant; the product has no separate Owner role.

---

## 6. Term and termination

6.1. This Agreement applies while the Merchant has an active account, and for the retention periods in the Terms / Annex A after suspension or cancellation.

6.2. Cancellation and withdrawal follow the Terms (Disp. 954/2025 buttons — UI pending #745).

---

## 7. Liability (provisional)

7.1. ArggonStores is not liable for fiscal or commercial content the Merchant enters, or for outages of ARCA or Mercado Pago outside the Platform.

7.2. Nothing in this clause 7 limits ArggonStores' legal duties under Ley 25.326 (especially arts. 9, 10 and 25) or liability for wilful misconduct or gross negligence. **TODO (lawyer):** reasonable quantitative cap for SMEs; Ley 24.240 if the Merchant is a consumer.

---

## 8. Governing law and venue

Unless the live Terms say otherwise, Argentine law and the courts of the Province of Córdoba apply (aligned with `/terms` §9), without prejudice to non-waivable consumer rights.

---

## Annex

- [Annex A — Data processing terms (Ley 25.326 art. 25)](data-processing-annex.md)
