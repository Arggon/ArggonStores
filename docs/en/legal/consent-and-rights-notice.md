# Consent and data-subject rights notice (Ley 25.326) (draft)

> **Draft — not in force in production.** Framework text for data subjects (shoppers, store staff and, where applicable, the Merchant as a person). Subject to licensed Argentine lawyer review. Complements `/privacy` and the [inventory](personal-data-inventory.md).
>
> Draft version: `2026-10-28-draft-741`. Last updated: 15/12/2026 (America/Buenos_Aires).

**This is not legal advice.** Spanish text in `docs/es-AR/legal/aviso-consentimiento-y-derechos.md` is authoritative on conflict.

---

## 1. Controller

The controller of ArggonStores' **own** databases (marketplace shopper accounts, store staff accounts, store and SaaS subscription data) is the **holder of the ArggonStores CUIT**.

- CUIT holder: a natural person registered as a sole trader in the simplified tax regime (monotributista). CUIT: **20-37956533-7**. Full name: **Gonzalo Matias Argañaraz**. Domicile: **Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba**.
- National Database Registry (AAIP) number: *TODO (#741) — administrative filing by the CUIT holder via TAD; do not invent a number.*
- Rights channel: `/contact` (a privacy email will be published when available).

For **Merchant end-customer** data in POS / storefront, the Merchant is **controller** and ArggonStores acts as **processor** under the [Merchant Agreement](merchant-agreement.md) and [Annex A](data-processing-annex.md) (#744).

---

## 2. Purposes and information (art. 6)

| Purpose | Typical data | Character |
|---|---|---|
| Create and manage shopper or store-staff accounts | Name, email, phone, credentials | Required for the service |
| Process orders and delivery / pickup | Order and shipping data | Required to fulfil the order |
| Bill the Merchant's SaaS subscription | Merchant identity, plan, payment metadata (no PAN/CVV) | Required for the SaaS contract |
| Platform tax duties | Minimum billing data | Legal duty (hypothesis; contador) |
| Security / abuse prevention | Session tokens, device fingerprint | Required / **TODO (lawyer):** exact basis |

**TODO (product / lawyer):** field-by-field mandatory vs optional inventory (also open in `/privacy`).

Refusal to supply required data prevents completing registration, an order, or store signup.

---

## 3. Consent

3.1. Processing rests, as applicable, on performance of the contractual / service relationship, legal duties and, where the law requires it, the data subject's **free, informed and express consent** (Ley 25.326 arts. 5–6).

3.2. **Intended acceptance standard** (product / eng — checkboxes not yet wired on `dev`; see also #1004 for Merchant Terms/DPA). When creating an account, the data subject / Merchant:

1. acknowledges having read the [Privacy Policy](/privacy) (Ley 25.326 art. 6 information);
2. accepts the [Terms of Service](/terms) (contractual relationship);
3. **only if** a purpose requires specific consent (e.g. Platform marketing or an international transfer based solely on consent), ticks a **separate**, unchecked box with that purpose's text.

Purposes necessary to provide the service and meet legal duties are disclosed in `/privacy` and are not conditioned on a single generic “consent”. ArggonStores does **not** seek Platform marketing consent toward Merchant customers today (Annex A). A single “I accept Privacy and Terms” tick must **not** be the sole art. 5 consent for the transfer to the hosting in Campinas (Brazil; ADR-0019).

3.3. Consent for other purposes (e.g. Platform marketing to the Merchant's customers) is **not** sought today; Annex A states those data are not used for unrelated Platform marketing.

---

## 4. Access, rectification and deletion (arts. 14–16)

| Right | Statutory response time (toward the controller) | How to exercise (ArggonStores own databases) |
|---|---|---|
| **Access** (art. 14) | Within **ten (10) calendar days** | Account profile (edit and **JSON export** from the «Mis datos» section: account, addresses, orders with their payments, saved carts, withdrawal requests and sessions) or `/contact` |
| **Rectification** (art. 16) | Within **five (5) business days** | Profile / `/contact` |
| **Deletion / update** (art. 16) | Within **five (5) business days** | account deletion from the «Eliminar mi cuenta» section of the profile, or `/contact` (**deletion** anonymizes the account, the orders, the carts and the withdrawal requests, and closes every session; unavailable with orders in progress; fiscal-archive limits: purchase records are kept anonymized) |

For Merchant customer data under Annex A, data subjects should contact the **Merchant** first. ArggonStores will assist within product capabilities (Annex A §A.9).

Merchant data export promised in Terms still has **no endpoint/UI on `dev`** (#1002).

---

## 5. Recipients and international transfers

- **Stores** involved in an order (data needed to fulfil it).
- **Mercado Pago** (payments and subscription preapproval); no PAN/CVV on ArggonStores infra.
- **Hostinger** (Hostinger International Ltd., Cyprus), data centre in **Campinas (Brazil)**: hosting of the edge, the web, the API and the PostgreSQL database (ADR-0019). Brazil is not an AAIP adequate country. The art. 12 transfer is intended to be covered by contractual clauses under Disp. **60-E/2016** Annex II and/or AAIP Res. **198/2023** or **188/2026**, plus Hostinger's data processing terms. Counsel must review those clauses and ArggonStores must adopt them with the provider (**TODO lawyer / prod blocker:** adopt them; if the contract differs from the model, present to AAIP within 30 calendar days).
  - **Merchant end-customers** (POS / storefront): Merchant (controller) → ArggonStores (processor, Annex A) → Hostinger, Campinas (sub-processor); the Merchant authorizes that path via the DPA.
  - **Platform-own databases** (marketplace shoppers, store staff, SaaS billing): the CUIT holder (controller) transfers to Hostinger under the Platform's transfer clauses and data processing terms; the Merchant Annex A does **not** by itself cover that path.
- **Microsoft Entra ID**: sign-in of the platform administrators. It processes the data of those accounts (name, email and group); it does not process data entrusted by the Merchant and does not host the Platform.
- **Resend** (Plus Five Five, Inc., United States; sending region `sa-east-1`, São Paulo, Brazil): outbound transactional email from `noreply@mail.arggonstores.com` (domain `mail.arggonstores.com`). Processes the recipient address and the outbound transactional message content.

See the [inventory](personal-data-inventory.md). There is no automatic backup outside the server: encrypted backups are kept for 30 days on the server and ArggonStores also keeps an encrypted copy in Argentina.

---

## 6. Supervisory authority (AAIP)

THE AGENCY FOR ACCESS TO PUBLIC INFORMATION, as the Control Body of Law No. 25.326, has the power to handle complaints and claims filed by those whose rights are affected by non-compliance with personal data protection rules.

More information: https://www.argentina.gob.ar/aaip/datospersonales  
(legend required by AAIP Res. 14/2018; also reproduced in `/privacy`).

---

## 7. Retention (summary)

- Merchant operational data after suspension for end-of-trial without payment method: **90 days**, with ≥7 days' notice before operational deletion (Terms/Privacy policy; **TODO eng:** job #1003).
- Platform Factura C / NC fiscal archive: **ten (10) years**.
- Marketplace shopper data: while the account is active and for order, claim and legal periods; account deletion from the profile (anonymizes the account, the orders, the carts and the withdrawal requests; purchase records are kept anonymized).

---

## 8. Status

Draft until lawyer review, AAIP registration (#741) and the product TODOs above ship.
