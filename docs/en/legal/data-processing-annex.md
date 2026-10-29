# Annex A — Data processing terms (Ley 25.326 art. 25) (draft)

> **Draft — not in force in production.** Subject to review by a licensed Argentine lawyer. Does not publish or bind until Legal reviews it and Gonzalo approves.
>
> Draft version: `2026-10-28-draft-744`. Last updated: 28/10/2026 (America/Buenos_Aires).
>
> Annex to the [Merchant Agreement](merchant-agreement.md). Sources: Ley 25.326 art. 25; Decree 1558/2001 art. 25; AAIP Res. 47/2018; AAIP Res. 198/2023.

**This is not legal advice.** Spanish text in `docs/es-AR/legal/anexo-encargado-tratamiento.md` is authoritative on conflict.

---

## A.1 Processor identification

- **Processor:** ArggonStores (platform CUIT holder).
  - Legal name: *TODO (CUIT holder, #739/#741) — to be completed before publication.*
  - CUIT: *TODO (CUIT holder, #739/#741) — to be completed before publication.*
  - Domicile: *TODO (CUIT holder, #739/#741) — to be completed before publication.*
  - Signatory: *TODO (CUIT holder, #739/#741) — to be completed before publication.*
  - AAIP registration: *TODO (CUIT holder, #739/#741) — to be completed before publication.*
- **Controller (for data under this Annex):** the Merchant.

---

## A.2 Subject matter

ArggonStores processes end-customer personal data **on the Merchant's behalf and instructions**, to provide POS, customer list, storefront, online orders and (when live) invoicing in the Merchant's name.

ArggonStores does **not** use that data for its own purposes unrelated to the service (e.g. Platform marketing to the Merchant's customers), except legal duty or documented Merchant instruction.

---

## A.3 Data categories and data subjects (code-verified on `dev`)

| Category | Fields (code) | Subjects | Source |
|---|---|---|---|
| Store customer (POS / Clientes) | `FullName`, `DocumentNumber?`, `Email?`, `Phone?`, `Notes?` | Merchant customers | Merchant entry / sale link |
| Storefront order | `CustomerName`, `CustomerEmail`, `CustomerPhone?`, shipping address fields, `Notes?` | Storefront buyers | Checkout |
| POS sale | `CustomerId?` → `StoreCustomer`, `CustomerName?` | Customers linked to a sale | POS |
| Payment metadata | `PaymentTransaction`: provider (Mercado Pago), amounts, preference/payment ids, status; **no PAN/CVV** | Related to the order | MP API / webhooks |

**Outside this Annex (ArggonStores is controller):** marketplace shopper accounts (`Customer` + `CustomerAddress`), Manager/cashier accounts, and SaaS subscription billing data.

**TODO (product):** field-by-field mandatory/optional inventory for Ley 25.326 art. 6 (also open in `/privacy`).

---

## A.4 Merchant instructions

4.1. The Merchant instructs ArggonStores to process data only to: (a) register and manage customers and sales; (b) process orders and fulfillment; (c) facilitate collection via Mercado Pago into the Merchant's account; (d) issue/transmit invoices when ARCA integration is live and delegation is active; (e) enable export and assisted ARCO rights; (f) meet legal duties applicable to the Platform as processor.

4.2. Under Ley 25.326 art. 25.1, ArggonStores will not disclose or apply the data to a purpose other than the contract, **not even for conservation**, except: (i) the **sub-processors** the Merchant **expressly authorizes** in §A.6 (and any added under that section's notice); (ii) competent authority orders; or (iii) written Merchant instruction. §A.6 authorization does not relieve ArggonStores of requiring each sub-processor to meet confidentiality and security duties compatible with this Annex and art. 9.

4.3. The Merchant warrants a lawful basis (Ley 25.326) to collect and commission processing of data entered or generated on the Platform, and that data subjects were informed where required.

---

## A.5 Security and confidentiality (arts. 9 and 10)

5.1. ArggonStores will apply technical and organizational security measures. Ley 25.326 **art. 9** security duties also bind the processor (Decree 1558/2001 art. 25 lit. b)). AAIP Res. 47/2018 is a **recommended** (referential) catalogue; it does not replace the legal duty. The table below describes implementation status honestly and does **not** claim full compliance while Proposed/TODO items remain:

| Measure | Status on `dev` / infra (checked 28/10/2026) |
|---|---|
| Per-store isolation (`StoreId`) | Per-query predicates; ADR-0008 (global EF filter / RLS) still **Proposed** |
| No PAN/CVV on own infra | Mercado Pago Checkout / tokens; `PaymentTransaction` stores ids and amounts only |
| HttpOnly / Secure session cookies | See `/privacy` |
| Platform secrets / certificates | Key Vault in custody design (#739); **TODO:** confirm prod |
| Audit logs | Partial (webhooks, OAuth); **TODO:** required inventory |
| Environment separation | Dev / CI / prod via Azure pipelines |

5.2. **Confidentiality (Ley 25.326 art. 10; Decree 1558/2001 art. 25).** ArggonStores and its staff or sub-processors with access to Annex data will keep them secret and will not disclose or use them outside the Merchant's instructions and this Annex, including after the relationship ends, to the extent art. 10 requires. The duty yields to a competent authority order or legal obligation, with notice to the Merchant when the law allows.

5.3. **Incidents:** notify the Merchant **without undue delay** (proposed operational target: **72 hours** from awareness — **TODO (lawyer):** no fixed Argentine statutory deadline verified). Include facts, affected data and measures taken where possible. The Merchant remains controller toward data subjects and, where applicable, toward ARCA for wrongful invoices.

---

## A.6 Sub-processors

Current authorized sub-processors (minimum verified list):

| Sub-processor | Role | Location / note |
|---|---|---|
| **Mercado Pago** | Buyer payments into the Merchant's account; per-store OAuth; webhooks | Mercado Pago infrastructure. No PAN/CVV on ArggonStores. |
| **Microsoft Azure** | Hosting (API, PostgreSQL, containers). Observed prod region: **Brazil South** | Brazil is **not** on Argentina's adequate-protection list. Art. 12 transfer: this Annex + AAIP Res. 198/2023 / Disp. 60-E/2016 clauses + Microsoft DPA — **TODO (lawyer):** processor→sub-processor chain. |

**No transactional email provider found in code** (SendGrid, ACS Email, SMTP, etc.). When email exists, add it here with prior notice.

ArggonStores will notify the Merchant **by email** at the registered address, at least **fifteen (15) calendar days** in advance, before adding a material new sub-processor, with a right to object on data-protection grounds. If the Merchant objects with grounds and no reasonable alternative exists, the Merchant may cancel without surcharge under the Terms. (**TODO (lawyer):** whether the period should be 30 days; **TODO (product):** public sub-processor page.)

---

## A.7 International transfers

7.1. Azure Brazil South hosting is an international transfer of Annex data.

7.2. Provisional mechanisms: (a) Merchant acceptance of this Annex; (b) model clauses under **Disp. DNPDP 60-E/2016 Annex II** (provision of services) and/or model clauses under **AAIP Res. 198/2023** (which does not repeal Disp. 60-E/2016); (c) Microsoft DPA applicable to hosting. **TODO (lawyer):** whether Microsoft's DPA differs from the models and must be filed with AAIP (Disp. 60-E/2016 art. 2); which model applies to the processor→sub-processor chain; US geo-backup (§7.3).

7.3. PostgreSQL Flexible Server geo-redundant backup in production is **not enabled** (confirmed in deploy policy #940 / `prod-deploy-strategy.md`: "geo-redundant backup off"; geo-restore unavailable). Data region remains **Brazil South**. If geo-backup or another region is enabled later, list it here before activation and notify the Merchant as a sub-processor / transfer change.

---

## A.8 Retention, export, return and destruction

8.1. **Operational retention (Terms / Privacy policy, PR #987):** after suspension for end-of-trial without payment method, operational Merchant data is kept **90 days** from suspension, with ≥7 days' email + in-app notice before deletion. During those **90 days** after suspension, the processing mandate **continues** solely for retention, access, export and possible reactivation; it does not authorize new uses. Operational destruction at the end of that window follows §8.5 and the Terms. **TODO (eng):** no 90-day purge job found on `dev`; documentary commitment only today.

8.1 bis. **Click-wrap evidence (#1004 / #1009):** Merchant Agreement / DPA acceptance rows (`MerchantAgreementAcceptances`) and published text snapshots (`MerchantAgreementDocuments`) are **excluded** from the 90-day operational purge and from store-delete cascades. Keep them until **5 years after the commercial relationship ends** (provisional — CCyC art. 2560; **lawyer to confirm**), then destroy under an audited process. IP and User-Agent are stored only as acceptance evidence.

8.2. **Fiscal archive (Terms / Privacy):** Factura C / credit notes **issued by ArggonStores** for the subscription, band charges and needed payment records: **ten (10) years** from year-end, in a restricted archive. That covers Platform-as-controller billing data, not necessarily the Merchant's own invoices.

8.3. **Merchant ARCA invoices (when live):** **TODO (lawyer / contador):** whether retention (~10+ years) falls only on the Merchant as issuer (so ArggonStores returns/exports then deletes) or whether the Representante must keep copies.

8.4. **Export:** Terms promise Merchant data export in every account state, not conditioned on payment. **Shipped:** Manager CSV/JSON export via [#1023](https://github.com/Arggon/ArggonStores/pull/1023) (merge `6100a05b`); available under `CanExport` including Suspended/Cancelled. Marketplace shopper export remains TODO (#742). **TODO (product):** deletion/purge that preserves the legal fiscal archive (#1003); streaming [#1025](https://github.com/Arggon/ArggonStores/issues/1025); export indexes [#1029](https://github.com/Arggon/ArggonStores/issues/1029).

8.5. **End of processing (Ley 25.326 art. 25.2).** When the contractual service ends, ArggonStores will **destroy** personal data processed under this Annex, except: (a) ArggonStores' own legal retention under §§8.2 and 8.3; or (b) the Merchant's **express authorization** to store the data when further commissions are reasonably foreseeable, under due security conditions and for up to **two (2) years**, per art. 25.2. When the Merchant requests **return** or export before destruction, ArggonStores will provide it in a reasonable format (CSV/JSON or other agreed form) and then destroy residual copies of the Annex data, except (a) or (b).

---

## A.9 ARCO assistance

ArggonStores will assist the Merchant, within product capabilities, with access, rectification and deletion requests (Ley 25.326 arts. 14–16) for Annex data. Statutory response deadlines toward the data subject remain the **Controller's** (Merchant), unless the law imposes a separate processor duty.

Coordination channel: `/contact` (a privacy email address will be published when available).

---

## A.10 Audit

The Merchant may request, with reasonable notice, reasonable information on compliance with this Annex. **TODO (lawyer):** scope/frequency; **TODO (security):** evidence pack.

---

## A.11 Term

This Annex lasts for the Merchant Agreement and later retention periods. Click-wrap (version + timestamp) is the intended mechanism; **TODO (lawyer):** validity under CCyC arts. 984–989.

---

## A.12 Open questions for counsel

1. Is a click-accepted processor agreement valid, or is a signature required?
2. What invoice retention applies after account closure, and must ArggonStores keep copies?
3. What liability cap is reasonable for SME merchants?
4. Are Microsoft's DPA + Res. 198/2023 clauses enough for Brazil South?
