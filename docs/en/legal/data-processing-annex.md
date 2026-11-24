# Annex A — Data processing terms (Ley 25.326 art. 25) (draft)

> **Draft — not in force in production.** Subject to review by a licensed Argentine lawyer. Does not publish or bind until Legal reviews it and it is approved for publication.
>
> Draft version: `2026-11-13-draft-4`. Last updated: 13/11/2026 (America/Buenos_Aires).
>
> Annex to the [Merchant Agreement](merchant-agreement.md). Sources: Ley 25.326 art. 25; Decree 1558/2001 art. 25; AAIP Res. 47/2018; AAIP Res. 198/2023.

**This is not legal advice.** Spanish text in `docs/es-AR/legal/anexo-encargado-tratamiento.md` is authoritative on conflict.

---

## A.1 Processor identification

- **Processor:** ArggonStores (platform CUIT holder).
  - Legal name: *To be completed before publication.*
  - CUIT: *To be completed before publication.*
  - Domicile: *To be completed before publication.*
  - Signatory: *To be completed before publication.*
  - AAIP registration: *To be completed before publication.*
- **Controller (for data under this Annex):** the Merchant.

---

## A.2 Subject matter

ArggonStores processes end-customer personal data **on the Merchant's behalf and instructions**, to provide the point of sale, customer list, online storefront, online orders and (when live) invoicing in the Merchant's name.

ArggonStores does **not** use that data for its own purposes unrelated to the service (e.g. Platform marketing to the Merchant's customers), except legal duty or documented Merchant instruction.

---

## A.3 Data categories and data subjects

| Category | Data (plain language) | Subjects | Source |
|---|---|---|---|
| Store customer (point of sale / Customers) | Full name; identity document (optional); email (optional); phone (optional); notes (optional) | The Merchant's customers (natural or legal persons) | Merchant entry or link on a sale |
| Online storefront order | Buyer name, email and phone; shipping address; notes | Buyers on the Merchant's storefront | Checkout (account or guest) |
| Point-of-sale sale | Linked customer identity (if any) and name on the ticket | Customers linked to a sale | Point of sale |
| Payment metadata | Payment provider (Mercado Pago), amounts, operation identifiers and status; **no card number or security code** | Related to the order or sale | Mercado Pago notices and API |

**Outside this Annex (ArggonStores is controller):** marketplace shopper accounts, store staff accounts (management and cashier), and SaaS subscription billing data for ArggonStores.

Field-by-field mandatory/optional detail for Ley 25.326 art. 6 lives in the Privacy Policy and the internal inventory; this Annex describes the processing categories.

---

## A.4 Merchant instructions

4.1. The Merchant instructs ArggonStores to process data only to: (a) register and manage customers and sales; (b) process orders and fulfillment; (c) facilitate collection via Mercado Pago into the Merchant's account; (d) issue or transmit invoices when tax-authority integration is live and delegation is active; (e) enable export and assisted access, rectification and deletion rights; (f) meet legal duties applicable to the Platform as processor.

4.2. Under Ley 25.326 art. 25.1, ArggonStores will not disclose or apply the data to a purpose other than the contract, **not even for conservation**, except: (i) the **sub-processors** the Merchant **expressly authorizes** in §A.6 (and any added under that section's notice); (ii) competent authority orders; or (iii) written Merchant instruction. §A.6 authorization does not relieve ArggonStores of requiring each sub-processor to meet confidentiality and security duties compatible with this Annex and art. 9.

4.3. The Merchant warrants a lawful basis (Ley 25.326) to collect and commission processing of data entered or generated on the Platform, and that data subjects were informed where required.

---

## A.5 Security and confidentiality (arts. 9 and 10)

5.1. ArggonStores will apply technical and organizational security measures. Ley 25.326 **art. 9** security duties also bind the processor (Decree 1558/2001 art. 25 lit. b)). AAIP Res. 47/2018 is a **recommended** (referential) catalogue; it does not replace the legal duty. The table below describes implementation status honestly and does **not** claim full compliance:

| Measure | Status (checked 31/10/2026) |
|---|---|
| Per-store data isolation | Every query is limited to the Merchant's store; further database-level isolation hardening remains ongoing |
| No card data on own infrastructure | Payments run through Mercado Pago (redirect or tokenization); ArggonStores stores operation identifiers and amounts, not the card number or security code |
| HttpOnly / Secure session cookies | Applied to shopper and staff sessions (see `/privacy`) |
| Platform secrets and certificates | Custody via the cloud provider's secrets service; production deployment is confirmed before publication |
| Audit logs | Partial (payment notices, payment-account linking); the inventory of required logs is completed in the security plan |
| Environment separation | Development, continuous integration and production separated by the deployment process |

5.2. **Confidentiality (Ley 25.326 art. 10; Decree 1558/2001 art. 25).** ArggonStores and its staff or sub-processors with access to Annex data will keep them secret and will not disclose or use them outside the Merchant's instructions and this Annex, including after the relationship ends, to the extent art. 10 requires. The duty yields to a competent authority order or legal obligation, with notice to the Merchant when the law allows.

5.3. **Incidents:** notify the Merchant **without undue delay**. Operational target: **seventy-two (72) hours** from awareness (ArggonStores' own operational target; not a fixed Argentine statutory deadline). Include facts, affected data and measures taken where possible. The Merchant remains controller toward data subjects and, where applicable, toward the tax authority for wrongful invoices.

---

## A.6 Sub-processors

> **TODO (counsel): approve before publication — this revision is a draft and is NOT legally approved.** Technical change in this revision: the Microsoft Azure row names the public hosts `arggonstores.com` and `api.arggonstores.com`; Cloudflare Email Routing is added as a sub-processor and §A.7 adds the international-transfer table.

Current authorized sub-processors:

| Sub-processor | Role | Location / note |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Processing of shopper payments into the Merchant's account; per-store linking; payment notices | Argentina / Mercado Pago infrastructure. ArggonStores does not store card numbers or security codes. |
| **Microsoft Azure** | Hosting (application, database and containers). Public hosts: **https://arggonstores.com** (storefront / POS, Azure Static Web Apps) and **https://api.arggonstores.com** (public API, Azure Container Apps); the internal Container Apps hostname (`*.brazilsouth.azurecontainerapps.io`) is a technical detail only. Production regions: **Brazil South** (Brazil) for the application/containers, **Chile Central** (Chile) for the PostgreSQL database (ADR-0013) | Neither Brazil nor Chile is **on Argentina's list of adequate countries. International transfer (art. 12): AAIP Res. 198/2023 model clauses and/or Disp. 60-E/2016 Annex II, together with Microsoft's data processing terms for the hosting. Merchant acceptance of this Annex does not replace those clauses. |
| **Cloudflare** (Email Routing) | Receives and forwards mail for the public aliases `hola@arggonstores.com` and `security@arggonstores.com` (not used for shopper email) | United States / Cloudflare infrastructure. International transfer (art. 12): AAIP Res. 198/2023 model clauses and/or Disp. 60-E/2016 Annex II, together with Cloudflare's data processing terms for the service. Merchant acceptance of this Annex does not replace those clauses. |

If ArggonStores later adds a transactional email provider or another materially new sub-processor, it will add them to this list under the prior-notice rules of this section.

No transactional email sending is enabled today. When it is enabled (ACS/Microsoft) it will be added as a sub-processor under the prior-notice rules of this section.

ArggonStores will notify the Merchant by email at the registered address —and, while the transactional sending channel is not available, by a **prominent in-app notice**— **at least fifteen (15) calendar days** before adding a materially new sub-processor, with a right to object on data-protection grounds. If the Merchant objects on founded grounds and no reasonable alternative exists, the Merchant may cancel without surcharge under the Terms.

---

## A.7 International transfers

7.1. Hosting in Azure (Brazil South for the application/containers; Chile Central for the PostgreSQL database since ADR-0013) implies an international transfer of Annex data.

7.2. Intended mechanisms (provisional, subject to professional review before publication): (a) standard contractual clauses under **Disp. DNPDP 60-E/2016 Annex II** (services) and/or model clauses under **AAIP Res. 198/2023** (which do not repeal Disp. 60-E/2016); (b) Microsoft's data processing terms applicable to the hosting; (c) Cloudflare's data processing terms applicable to Email Routing (USA). Merchant acceptance of this Annex is not sufficient by itself: art. 12 of Ley 25.326 allows transfer to non-adequate countries only through its listed exceptions.

7.2 bis. Adopting/signing the model clauses with each importer, and submitting them to the AAIP where applicable (Disp. 60-E/2016 art. 2), is a step pending professional review.

7.2 ter. Destinations and intended mechanism:

| Destination country | Provider / service | Intended mechanism |
|---|---|---|
| **Brazil** | Microsoft Azure — application and containers | Disp. DNPDP 60-E/2016 Annex II and/or AAIP Res. 198/2023 + Microsoft data processing terms |
| **Chile** | Microsoft Azure — PostgreSQL database | same |
| **United States** | Cloudflare Email Routing (`hola@`/`security@`) | AAIP Res. 198/2023 and/or Disp. 60-E/2016 Annex II + Cloudflare terms |
| *(future)* United States | ACS / Microsoft transactional email | to be defined before enabling |

7.3. Geo-redundant database backup in production is **not enabled**. The application/containers remain in **Brazil South**; the PostgreSQL database is in **Chile Central** (ADR-0013). If geo-backup is enabled later, it must be listed here before activation and notified to the Merchant as a sub-processor or transfer change.

---

## A.8 Retention, export, return and destruction

8.1. **Operational retention (Terms / Privacy policy):** after suspension for end-of-trial without a payment method, operational Merchant data (catalog, orders, configuration, account) is kept for **ninety (90) days** from suspension, with at least seven (7) days' email and in-app notice before deletion. During those **ninety (90) days** after suspension, the processing mandate **continues** solely for retention, access, export and possible reactivation; it does not authorize new uses. Operational destruction at the end of that window is provided for through a **controlled** automated process (prior Merchant export, §8.1 bis exclusions, and Platform safeguards). That process is **not enabled by default in production**; it runs only when the Platform expressly turns it on under those safeguards. Until then, retention and destruction follow this Annex, the Terms and the Platform's operational activation.

8.1 bis. **Agreement and Annex acceptance evidence:** acceptance records (version, text fingerprint, locale, role, checkbox label and timestamp) and the published texts that were accepted are **excluded** from the ninety-day operational purge and from store-delete cascades. They are kept until **five (5) years after the commercial relationship ends** (provisional period aligned with CCyC art. 2560, subject to professional confirmation), then destroyed under an audited process. IP address and user agent are stored only as acceptance evidence.

8.2. **Fiscal archive (Terms / Privacy):** Factura C / credit notes **issued by ArggonStores** for the subscription, band charges and needed payment records: **ten (10) years** from year-end, in a restricted archive. That covers Platform-as-controller billing data, not necessarily the Merchant's own invoices.

8.3. **Merchant tax invoices (when live):** fiscal retention of invoices issued in the Merchant's name falls, in principle, on the Merchant as issuer. ArggonStores will facilitate export or return of that Annex data and, unless it has its own legal duty or different instructions, will not keep it beyond this Annex and the Terms. Exact scope when ArggonStores acts as tax representative is confirmed before that feature goes live in production.

8.4. **Export:** the Merchant may export the store's operational data as CSV or JSON from the management panel in every account state (including Suspended or Cancelled), without conditioning export on payment. The file includes, as applicable to that store: store profile and non-secret configuration; catalog and prices; store customers; online orders and line items; point-of-sale sales and line items; payment metadata (amounts, status and operation identifiers, no card data); stock movements; cash shifts; store staff (no passwords); and subscription data. It does not include secrets, tokens, raw payment-notice payloads or marketplace shopper accounts. Marketplace shopper-account export, where applicable, is a separate flow outside this Annex.

8.5. **End of processing (Ley 25.326 art. 25.2).** When the contractual service ends, ArggonStores will **destroy** personal data processed under this Annex, except: (a) ArggonStores' own legal retention under §§8.2 and 8.3; or (b) the Merchant's **express authorization** to store the data when further commissions are reasonably foreseeable, under due security conditions and for up to **two (2) years**, per art. 25.2. When the Merchant requests **return** or export before destruction, ArggonStores will provide it in a reasonable format (CSV/JSON or other agreed form) and then destroy residual copies of the Annex data, except (a) or (b).

---

## A.9 ARCO assistance

ArggonStores will assist the Merchant, within product capabilities, with access, rectification and deletion requests (Ley 25.326 arts. 14–16) for Annex data. Statutory response deadlines toward the data subject remain the **Controller's** (Merchant), unless the law imposes a separate processor duty.

Coordination channel: **hola@arggonstores.com** and `/contact`; for security incidents, **security@arggonstores.com**.

---

## A.10 Audit

The Merchant may request, with reasonable notice, reasonable information on compliance with this Annex (reports, questionnaires or control extracts), at a frequency and scope consistent with Platform operations and with confidentiality owed to the Platform and other merchants.

---

## A.11 Term

This Annex applies for the life of the Merchant Agreement and any later retention periods. Acceptance is recorded immutably with the accepted text version and fingerprint, locale, acceptor role, checkbox-label version and server date and time.
