# Annex A — Data processing terms (Ley 25.326 art. 25) (draft)

> **Draft — not in force in production.** Subject to review by a licensed Argentine lawyer. Does not publish or bind until Legal reviews it and it is approved for publication.
>
> Draft version: `2026-12-05-draft-6`. Last updated: 05/12/2026 (America/Buenos_Aires).
>
> Annex to the [Merchant Agreement](merchant-agreement.md). Sources: Ley 25.326 art. 25; Decree 1558/2001 art. 25; AAIP Res. 47/2018; AAIP Res. 198/2023; AAIP Res. 188/2026.

**This is not legal advice.** Spanish text in `docs/es-AR/legal/anexo-encargado-tratamiento.md` is authoritative on conflict.

---

## A.1 Processor identification

- **Processor:** ArggonStores (platform CUIT holder).
  - CUIT holder: a natural person registered as a sole trader in the simplified tax regime (monotributista). Full name: **Gonzalo Matias Argañaraz**.
  - CUIT: **20-37956533-7**.
  - Domicile: **Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba**.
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

| Measure | Status (checked 31/10/2026, except the rows that state another date) |
|---|---|
| Per-store data isolation | Every query is limited to the Merchant's store; further database-level isolation hardening remains ongoing |
| No card data on own infrastructure | Payments run through Mercado Pago (redirect or tokenization); ArggonStores stores operation identifiers and amounts, not the card number or security code |
| HttpOnly / Secure session cookies | Applied to shopper and staff sessions (see `/privacy`) |
| Platform secrets and certificates | Secrets live in environment files on the production server, readable by the deploy user and by the containers that use them; TLS certificates are issued by Let's Encrypt and kept by the edge in a volume of the server. No external secrets service is used (checked 05/12/2026) |
| Data Protection keys at rest | Kept in a volume of the production server, not encrypted at rest; encrypting them at rest is pending (checked 05/12/2026) |
| Audit logs | Partial (payment notices, payment-account linking); the inventory of required logs is completed in the security plan |
| Environment separation | Development, continuous integration and production separated by the deployment process |

5.2. **Confidentiality (Ley 25.326 art. 10; Decree 1558/2001 art. 25).** ArggonStores and its staff or sub-processors with access to Annex data will keep them secret and will not disclose or use them outside the Merchant's instructions and this Annex, including after the relationship ends, to the extent art. 10 requires. The duty yields to a competent authority order or legal obligation, with notice to the Merchant when the law allows.

5.3. **Incidents:** notify the Merchant **without undue delay**. Operational target: **seventy-two (72) hours** from awareness (ArggonStores' own operational target; not a fixed Argentine statutory deadline). Include facts, affected data and measures taken where possible. The Merchant remains controller toward data subjects and, where applicable, toward the tax authority for wrongful invoices.

---

## A.6 Sub-processors

> **TODO (counsel): approve before publication — this revision is a draft and is NOT legally approved.** Technical change in this revision: hosting moves to a Hostinger server in Campinas (Brazil), the text states the current status of keys at rest, backups, logs and email, and §A.7 now describes the transfer to Brazil.

Current authorized sub-processors:

| Sub-processor | Role | Location / note |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Processing of shopper payments into the Merchant's account; per-store linking; payment notices | Argentina / Mercado Pago infrastructure. ArggonStores does not store card numbers or security codes. |
| **Hostinger** (Hostinger International Ltd., Cyprus) | Hosting of the edge, the web, the API and the PostgreSQL 16 database, all in containers. Public hosts: **https://arggonstores.com** (storefront / POS) and **https://api.arggonstores.com** (public API). One Linux server rented from Hostinger, in its data centre of **Campinas (Brazil)** (ADR-0019). The hosting provider changed on 04/12/2026 | Brazil is not on Argentina's list of adequate countries. International transfer (art. 12): see §A.7, together with Hostinger's data processing terms applicable to the hosting. Merchant acceptance of this Annex does not replace the clauses that §A.7 declares pending. |
| **Cloudflare** (Email Routing) | Receives and forwards mail for the public aliases `hola@arggonstores.com` and `security@arggonstores.com` (not used for shopper email) | United States / Cloudflare infrastructure. International transfer (art. 12): AAIP Res. 198/2023 model clauses and/or Disp. 60-E/2016 Annex II, together with Cloudflare's data processing terms for the service. Merchant acceptance of this Annex does not replace those clauses. |

If ArggonStores later adds a transactional email provider or another materially new sub-processor, it will add them to this list under the prior-notice rules of this section.

No transactional email sending is enabled today and the provider has not been chosen. When it is enabled, the email provider will be added as a sub-processor under the prior-notice rules of this section.

ArggonStores will notify the Merchant by email at the registered address —and, while the transactional sending channel is not available, by a **prominent in-app notice**— **at least fifteen (15) calendar days** before adding a materially new sub-processor, with a right to object on data-protection grounds. If the Merchant objects on founded grounds and no reasonable alternative exists, the Merchant may cancel without surcharge under the Terms. The hosting change of 04/12/2026 did not carry that prior notice: when it happened this Annex was a draft with no recorded acceptances and the transactional email channel was not available.

---

## A.7 International transfers

7.1. Hosting on a Hostinger server in Campinas (Brazil; ADR-0019) implies an international transfer of Annex data. The contracting entity, Hostinger International Ltd., is domiciled in Cyprus; the processing takes place in that data centre.

7.2. Intended mechanisms (provisional, subject to professional review before publication): (a) standard contractual clauses under **Disp. DNPDP 60-E/2016 Annex II** (services) and/or model clauses under **AAIP Res. 198/2023** (which do not repeal Disp. 60-E/2016) or under **AAIP Res. 188/2026** (clauses of Convention 108 of the Council of Europe); (b) Hostinger's data processing terms applicable to the hosting; (c) Cloudflare's data processing terms applicable to Email Routing (USA). Merchant acceptance of this Annex is not sufficient by itself: art. 12 of Ley 25.326 allows transfer to non-adequate countries only through its listed exceptions.

7.2 bis. Adopting/signing the model clauses with each importer, and submitting them to the AAIP where applicable (Disp. 60-E/2016 art. 2), is a step pending professional review. As of 05/12/2026 Hostinger's data processing terms incorporate the European Union standard contractual clauses (Decision 2021/914) and do not include the Argentine model clauses.

7.2 ter. Destinations and intended mechanism:

| Destination country | Provider / service | Intended mechanism |
|---|---|---|
| **Brazil** | Hostinger — edge, web, application, PostgreSQL database, backups and logs | Disp. DNPDP 60-E/2016 Annex II and/or AAIP Res. 198/2023 or 188/2026 + Hostinger data processing terms |
| **United States** | Cloudflare Email Routing (`hola@`/`security@`) | AAIP Res. 198/2023 and/or Disp. 60-E/2016 Annex II + Cloudflare terms |
| *(future)* to be defined | Transactional email provider, once enabled | to be defined before enabling |

7.3. There is no automatic backup outside the server. Database and key backups are encrypted with `age` and kept for **thirty (30) days on the same server**; they are not sent to other storage. ArggonStores also keeps an **encrypted copy off the server, in Argentina, on equipment under its control**. Container logs stay on the server, bounded in size, and are not sent to any external service. If a backup in another location or an external log service is enabled later, it must be listed here before activation and notified to the Merchant as a sub-processor or transfer change.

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
