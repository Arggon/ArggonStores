# Annex A — Data processing terms (Ley 25.326 art. 25)

> Version `2026-12-15`. In force since 15/12/2026 (America/Buenos_Aires).
>
> Annex to the Merchant Agreement. Rules: Ley 25.326 art. 25; Decree 1558/2001 art. 25; AAIP Res. 47/2018 (recommended security measures).

Spanish is authoritative if this translation conflicts with `docs/es-AR/legal/anexo-encargado-tratamiento.md`.

## A.1 Processor identification

- **Processor:** ArggonStores (platform CUIT holder).
  - CUIT holder: a natural person registered as a sole trader in the simplified tax regime (monotributista). Full name: **Gonzalo Matias Argañaraz**.
  - CUIT: **20-37956533-7**.
  - Domicile: **Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba**.
  - Signatory: the CUIT holder, in their own name.
- **Controller (for the data under this Annex):** the Merchant.

---

## A.2 Subject matter

ArggonStores processes end-customer personal data **on the Merchant's behalf and instructions**, to provide the point of sale, customer list, online storefront, online orders and (when it exists) invoicing in the Merchant's name.

ArggonStores does **not** use that data for its own purposes unrelated to the service (e.g. Platform marketing to the Merchant's customers), except legal duty or documented Merchant instruction.

---

## A.3 Data categories and data subjects

| Category | Data (plain language) | Subjects | Source |
|---|---|---|---|
| Store customer (point of sale / Customers) | Full name; identity document (optional); email (optional); phone (optional); notes (optional) | The Merchant's customers (natural or legal persons) | Merchant entry or link on a sale |
| Online storefront order | Buyer name, email and phone; shipping address; notes | Buyers on the Merchant's storefront | Checkout (account or guest) |
| Point-of-sale sale | Linked customer identity (if any) and name on the ticket | Customers linked to a sale | Point of sale |
| Payment metadata | Payment provider (Mercado Pago), amounts, operation identifiers and status; **no card number or security code** | Related to the order or sale | Mercado Pago notices and API |

**Outside this Annex (ArggonStores is controller, not processor):** marketplace shopper accounts and store staff accounts (management and cashier).

The field-by-field detail for the duty to inform of art. 6 of Ley 25.326 is in the Privacy Policy.

---

## A.4 Merchant instructions

4.1. The Merchant instructs ArggonStores to process data only to: (a) register and manage customers and sales; (b) process orders and their fulfillment or delivery; (c) facilitate collection via Mercado Pago into the Merchant's account; (d) issue or transmit invoices when tax-authority integration is live and delegation is active; (e) enable export and assisted access, rectification and deletion rights; (f) meet legal duties applicable to the Platform as processor.

4.2. Under Ley 25.326 art. 25.1, ArggonStores will not disclose or apply the data to a purpose other than the contract, **not even for conservation**, except: (i) the **sub-processors** the Merchant **expressly authorizes** in §A.6 (and any added under that section's notice); (ii) competent authority orders; or (iii) written Merchant instruction. §A.6 authorization does not relieve ArggonStores of requiring each sub-processor to meet confidentiality and security duties compatible with this Annex and art. 9.

4.3. The Merchant warrants a lawful basis (Ley 25.326) to collect and commission processing of data entered or generated on the Platform, and that data subjects were informed where required.

4.4. **Authorization of the hosting (art. 12).** The Merchant expressly authorizes that the data of the engagement be hosted on the server stated in §A.6, outside the Argentine Republic. The Merchant is answerable to data subjects for its own lawful basis for that transfer and for informing them of that destination (Ley 25.326 arts. 6 and 12; Decree 1558/2001, Annex I, art. 12).

---

## A.5 Security and confidentiality (arts. 9 and 10)

5.1. ArggonStores will apply technical and organizational security measures. Ley 25.326 **art. 9** security duties also bind the processor (Decree 1558/2001 art. 25 lit. b)). AAIP Res. 47/2018 provides a **recommended** (referential) catalogue; it does not replace the legal duty. The status as of 11/12/2026 is the one in the following table:

| Measure | Status (11/12/2026) |
|---|---|
| Per-store data isolation | Every query is limited to the Merchant's store |
| No card data on own infrastructure | Payments run through Mercado Pago (redirect or tokenization); ArggonStores stores operation identifiers and amounts, not the card number or security code |
| HttpOnly / Secure session cookies | Applied to shopper and staff sessions (see `/privacy`) |
| Platform secrets and certificates | Secrets live in environment files on the production server, readable by the deploy user and by the containers that use them; TLS certificates are issued by Let's Encrypt and kept by the edge in a volume of the server. No external secrets service is used |
| Data Protection keys at rest | New keys are encrypted at rest with a certificate generated on the production server, kept with its password in a separate file. The key created before 11/12/2026 remains unencrypted until it expires, scheduled for 03/04/2027, and until no data protected with it remains |
| Audit logs | Partial (payment notices, payment-account linking, acceptances of this Agreement and transfer consents) |
| Environment separation | Development, continuous integration and production separated by the deployment processes |

5.2. **Confidentiality (Ley 25.326 art. 10; Decree 1558/2001 art. 25).** ArggonStores and its staff or sub-processors with access to the data of the engagement will keep them secret and will not disclose or use them outside the Merchant's instructions and this Annex, including after the relationship ends, to the extent art. 10 requires. The duty yields to a competent authority order or legal obligation, with notice to the Merchant when the law allows.

5.3. **Incidents:** ArggonStores will notify the Merchant **without undue delay**. Operational target: **seventy-two (72) hours** from awareness (ArggonStores' own operational target; not a fixed Argentine statutory deadline). The notice will describe, where possible: facts, affected data and measures taken. The Merchant remains controller toward data subjects and, where applicable, toward the tax authority for wrongful invoices.

---

## A.6 Sub-processors

The Merchant authorizes the following current sub-processors:

| Sub-processor | Role | Location / note |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Processing of shopper payments into the Merchant's account; per-store linking; payment notices | Argentina / Mercado Pago infrastructure. ArggonStores does not store card numbers or security codes. |
| **Hostinger** (Hostinger International Ltd., Cyprus) | Hosting of the edge, the web, the API and the PostgreSQL 16 database, all in containers. Public hosts: **https://arggonstores.com** (storefront / POS) and **https://api.arggonstores.com** (public API). One Linux server rented from Hostinger, in its data centre of **Campinas (Brazil)** | Brazil is not on Argentina's list of adequate countries. International transfer (art. 12): the one in §A.7. |
| **Cloudflare** (Email Routing) | Receipt and forwarding of mail sent to ArggonStores' public contact addresses | United States / Cloudflare infrastructure. Not part of the engagement: it only processes the mail that the Merchant or its customers choose to send to those addresses. |
| **Resend** (Plus Five Five, Inc., United States) | Outbound transactional email sending from `noreply@mail.arggonstores.com` (domain `mail.arggonstores.com`) | Resend infrastructure in region **sa-east-1 (São Paulo, Brazil)**; provider established in the United States. Brazil and the United States are not on Argentina's list of adequate countries. International transfer (art. 12): the one in §A.7. |

If ArggonStores later adds another materially new sub-processor, it will add them to this list under the prior notice of this section.

ArggonStores will notify the Merchant **by a prominent in-app notice** and, when email sending is enabled, **by email** to the registered address, **at least fifteen (15) calendar days** before adding a materially new sub-processor, with a right to object on data-protection grounds. If the Merchant objects on founded grounds and no reasonable alternative exists, the Merchant may stop using the Platform at no cost.

---

## A.7 International transfers

7.1. Hosting on a Hostinger server in Campinas (Brazil) implies an international transfer of the data of the engagement. The contracting entity, Hostinger International Ltd., is domiciled in Cyprus; the processing takes place in that data centre.

7.2. Basis of the transfer (Ley 25.326 art. 12; Decree 1558/2001, Annex I, art. 12):

   (a) for the personal data of the Platform's users (shopper and merchant accounts), the **express consent of the data subject**. ArggonStores requests it separately, through a specific checkbox, when a shopper account is created, when an order is placed and when a merchant is registered, and records it with the date, the text version and the provider (§A.8.6);

   (b) for the data processed on the Merchant's behalf, the **Merchant's express authorization** of this Annex (§A.4.4); the Merchant is answerable to data subjects for its own lawful basis.

7.3. Contracts with the importers: Hostinger's data processing agreement applicable to the hosting incorporates the European Union standard contractual clauses (Decision 2021/914). Cloudflare's data processing terms apply to the Email Routing service, and Resend's (Plus Five Five, Inc.) data processing terms apply to outbound transactional email.

7.4. Destinations:

| Destination country | Provider / service | Data |
|---|---|---|
| **Brazil** | Hostinger — edge, web, application, PostgreSQL database, backups and logs | All the data of the engagement |
| **United States** | Cloudflare Email Routing (public contact addresses) | Only the mail sent to those addresses |
| **Brazil** / **United States** | Resend (Plus Five Five, Inc., United States; sending region `sa-east-1`, São Paulo, Brazil) — outbound transactional email from `noreply@mail.arggonstores.com` | Recipient email address and outbound transactional message content |

7.5. Database, key and certificate backups are encrypted with `age` and kept for **thirty (30) days on the same server**; they are not sent to other storage automatically. ArggonStores also keeps an **encrypted copy off the server, in Argentina, on equipment under its control**. Container logs stay on the server, bounded in size, and are not sent to any external service. If a backup in another location or an external log service is enabled later, it will be listed here before activation and the Merchant will be notified as a sub-processor or transfer change.

---

## A.8 Retention, export, return and destruction

8.1. **Operational retention:** for as long as the Merchant keeps its account. If the Merchant asks to be removed, the operational data of the engagement (catalog, orders, configuration, account) is deleted, except what §§8.2 and 8.3 allow to be kept. Before asking to be removed, the Merchant can export its data (§8.5). ArggonStores does not run an automated purge of inactive accounts today.

8.2. **Evidence of acceptances and consents:** the records of acceptance of this Agreement and this Annex (version, text fingerprint, locale, role, checkbox and date), together with the published texts accepted, are kept until **five (5) years after the commercial relationship ends**, and then destroyed. The records of the Merchant's transfer consents are destroyed together with the data of its store. IP address and user agent are stored only as evidence.

8.3. **Fiscal archive:** when a legal or fiscal duty obliges ArggonStores to keep records, it keeps them for the term that duty sets, in a separate archive with restricted access and only with the indispensable identification data.

8.4. **Merchant invoices (when invoicing before the tax authority exists):** the fiscal retention duty of invoices issued in the Merchant's name falls, in principle, on the Merchant as issuer. ArggonStores will facilitate export or return of that data of the engagement and, unless it has its own legal duty or different instructions, will not keep it beyond this Annex and the Agreement.

8.5. **Export:** the Merchant can export its store's operational data as CSV or JSON from the management panel at any time. The file includes, as applicable to that store: store profile and non-secret configuration; catalog and prices; store customers; online orders and line items; point-of-sale sales and line items; payment metadata (amounts, status and operation identifiers, no card data); stock movements; cash shifts; and store staff (no passwords). It does not include secrets, tokens, raw payment-notice payloads or marketplace shopper accounts. Marketplace shopper-account export is a separate flow, outside this Annex.

8.6. **Consent register:** ArggonStores keeps a register of the consents of §A.7.2 (a) with the date, the version and the text fingerprint, the provider and the country of destination. A shopper can consult them by exporting their data, and when the account is deleted the register of its consents is deleted with it.

8.7. **End of processing (Ley 25.326 art. 25.2).** Once the contractual service is fulfilled, ArggonStores will **destroy** the personal data processed under this Annex, except: (a) ArggonStores' own legal retention under §§8.2 and 8.3; or (b) the Merchant's **express authorization** to store the data when further commissions can reasonably be foreseen, under due security conditions and for up to **two (2) years**, per art. 25.2. When the Merchant requests **return** or export before destruction, ArggonStores will provide it in a reasonable format (CSV/JSON or other agreed form) and then destroy residual copies of the data of the engagement, except (a) or (b).

---

## A.9 ARCO assistance

ArggonStores will assist the Merchant, within product capabilities, with access, rectification and deletion requests (Ley 25.326 arts. 14–16) for data processed under this Annex. Statutory response deadlines toward the data subject remain the **Controller's** (the Merchant), unless the law imposes a separate processor duty.

Platform channel for coordination: **hola@arggonstores.com** and `/contact`; for security incidents, **security@arggonstores.com**.

---

## A.10 Audit

The Merchant may request, with reasonable notice, reasonable information on compliance with this Annex (reports, questionnaires or control extracts), at a frequency and scope consistent with the Platform's operation and confidentiality and that of other merchants.

---

## A.11 Term

This Annex applies for the life of the Merchant Agreement and the later retention periods. Acceptance is recorded immutably with the version and fingerprint of the accepted text, the locale, the acceptor's role, the checkbox text version and the server date and time.
