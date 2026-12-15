# Inventory of databases / tables holding personal data (Ley 25.326) (draft)

> **Draft — not in force in production.** Technical inventory for AAIP registration (#741) and art. 6 information duties. Subject to lawyer review. Does not replace the sworn AAIP filing.
>
> Draft version: `2026-10-28-draft-741`. Last updated: 15/12/2026 (America/Buenos_Aires).
>
> Source: EF Core `PosDbContext` + `src/api/ArggonStores.Domain/Entities/` and `PosDbContextModelSnapshot.cs` on `dev` at this PR. Storage: see §Storage.

**This is not legal advice.** Spanish text in `docs/es-AR/legal/inventario-bases-datos-personales.md` is authoritative on conflict. The CUIT holder is Gonzalo Matias Argañaraz, a natural person registered as a sole trader in the simplified tax regime (monotributista), CUIT 20-37956533-7. The AAIP registration number remains **TODO (#741)**.

---

## Storage location

| Resource | Repo evidence | Region / note |
|---|---|---|
| PostgreSQL 16 (sole app DB) | `PosDbContext`; `compose/production/docker-compose.yml`; [`docs/runbooks/deploy-stack.md`](../../runbooks/deploy-stack.md) | **Campinas (Brazil)**, in a container on the Hostinger production server (ADR-0019). Brazil is **not** on Argentina's adequate-protection list → art. 12 international transfer. |
| Hostinger Linux server: edge (Caddy), web and API in containers | Public hosts: **https://api.arggonstores.com** (public API) and **https://arggonstores.com** (storefront / POS). Production stack: `compose/production/` | Campinas (Brazil). The hosting provider changed on 04/12/2026. |
| Database and Data Protection key backup | `compose/production/backup/`; [`docs/runbooks/deploy-stack.md`](../../runbooks/deploy-stack.md) | Encrypted with `age`, **30 days on the same server**; no automatic upload to external storage. ArggonStores also keeps an encrypted copy in Argentina, on equipment under its control. |
| Mercado Pago | OAuth / Checkout / preapproval; no PAN/CVV on own infra | Mercado Pago infrastructure |
| Container logs | `scripts/deploy/provision-host.sh` (rotation and bounded size) | They stay on the server; they are not sent to an external service. |
| Resend (Plus Five Five, Inc., United States) | Outbound transactional email (`Email__FromAddress=noreply@mail.arggonstores.com`, domain `mail.arggonstores.com`; [`docs/runbooks/transactional-email.md`](../../runbooks/transactional-email.md)) | Region **sa-east-1 (São Paulo, Brazil)**; provider established in the United States. Brazil and the United States are **not** on Argentina's adequate-protection list → art. 12 international transfer. |
| Microsoft Entra ID | `docs/runbooks/platformadmin-entra.md`; `PlatformAdmin` authentication scheme of the API | Sign-in of the platform administrators. It processes the data of those accounts (name, email and group); it holds no Merchant data and does not host the Platform. |

**Resolved (04/12/2026):** there are no external log or telemetry services any more; logs stay on the server. **TODO (infra):** review which personal data those logs and the server backups may contain.

---

## How to read the table

- **ArggonStores role:** *Controller* (own databases) or *Processor* (Merchant data under [Annex A / DPA](data-processing-annex.md), #744 / PR #998).
- **Legal basis (provisional):** lawyer TODO; operational hypothesis aligned with Terms/Privacy.
- **Retention:** as in `/privacy` and `/terms`, or **TODO** if deletion is not implemented.

---

## Inventory (tables with personal data or linked identifiers)

| EF table | Personal / sensitive fields (code) | Data subject | ArggonStores role | Purpose | Legal basis (provisional) | Retention | Notes |
|---|---|---|---|---|---|---|---|
| `Customers` | `Email`, `FullName`, `Phone?`, `PasswordHash`, reset tokens | Marketplace shopper | **Controller** | Shopper account, login, linked orders | Contract / service (hypothesis) | While account active + order/claim/legal (`/privacy` §5); deletion from the profile (anonymizes the account and closes the sessions) | Not POS `StoreCustomer` |
| `CustomerAddresses` | Address lines, city, province, postal code | Marketplace shopper | **Controller** | Account shipping addresses | Idem | With account | |
| `EcommerceCarts` | `CustomerEmail?`, `CustomerId?` | Shopper / guest | **Controller** | Pre-checkout cart | Idem | **TODO:** abandoned-cart retention undocumented | |
| `EcommerceOrders` | `CustomerName`, `CustomerEmail`, `CustomerPhone?`, shipping address (`ShippingAddressLine1/2`, `City`, `StateOrProvince`, `PostalCode?`), `Notes?`, `CustomerId?`, `OrderToken?` | Merchant storefront buyer | **Processor** | Fulfil Merchant online order | Merchant instructions (art. 25) | Merchant ops: 90 days post-suspension (policy); Merchant export shipped (#1002 / #1023); 90-day purge job present (#1003; `OperationalPurgeEnabled=false` / dry-run by default) | `StoreId`-scoped |
| `EcommerceOrderItems` | `ProductName` (not personal data of a natural person) | — | — | Order line detail | — | With the order | No natural-person PII |
| `PaymentTransactions` | `StoreId` (required, ADR-0008 S4 / #1036), provider ids, amounts, statuses; **no PAN/CVV** | Related to order / store | **Processor** / payment metadata | MP collection | Instructions + payment trail | With order / platform fiscal archive when applicable | Defined in `EcommerceOrder.cs` (`PaymentTransaction`) |
| `StoreCustomers` | `FullName`, `DocumentNumber?`, `Email?`, `Phone?`, `Notes?` | Merchant's customer | **Processor** | POS / Clientes list | Merchant instructions | Merchant ops policy | |
| `Sales` | `CustomerName?`, `CustomerDocument?`, `CustomerId?` (→ StoreCustomer), `CashierName?`, `CashierId?` | Merchant customer; cashier | **Processor** (customer); staff = store account | Sale ↔ customer link | Instructions / service | Ops + possible Merchant fiscal duties (**TODO lawyer**) | |
| `Users` | `Username`, `FullName`, `PasswordHash`, `Role`, `StoreId?` | Store staff | **Controller** | Manager/POS auth | SaaS contract | While active; **TODO:** staff offboarding policy | `UserRole` = Cashier/Manager only |
| `MerchantAgreementAcceptances` | `UserId`, `StoreId`, `IpAddress?`, `UserAgent?`, `DocumentType`, `DocumentVersion`, `DocumentSha256`, `Locale`, `AcceptedByRole`, `CheckboxLabelVersion`, `CheckboxStartedUnticked`, `AcceptedAtUtc` | Store staff (acceptor) | **Controller** | Click-wrap evidence for Merchant Agreement (Terms) / DPA (#1004) | SaaS contract / consent evidence (hypothesis) | Excluded from 90-day operational purge (#1003); retain ~5 years after commercial relationship ends (**TODO lawyer**; CCyC art. 2560 provisional) | Append-only; `CheckboxStartedUnticked` always true at create (UI starts unticked); `IpAddress` is length-capped (64 chars), not octet-masked; companion `MerchantAgreementDocuments` is published-text catalogue (no natural-person PII) |
| `RefreshTokens` | `TokenHash`, subject ids, `DeviceFingerprint?` | Staff or shopper | **Controller** | Session refresh | Service | Until expiry/revoke | |
| `Stores` | Name, address, phone?, email?, `Cuit?`, `LegalName?`, geo, subdomain | Merchant | **Controller** (SaaS relationship) | Storefront + SaaS billing | SaaS contract | 90-day ops + 10-year platform Factura C archive | |
| `StoreSettings` | `MercadoPagoSellerEmail?`, encrypted MP tokens, MP user/collector ids | Merchant / MP seller | **Controller** | MP integration | Contract | With store | |
| `StoreSubscriptions` | `MpPayerId?`, `MpCardIdLast4?`, preapproval id, access states | Merchant (payer) | **Controller** | SaaS subscription | Contract | With subscription + fiscal archive | Last4 only |
| `StoreSubscriptionEvents` | Events linked to `StoreId` / subscription | Merchant | **Controller** | Subscription audit trail | Contract / audit duty | **TODO:** event retention not fixed in code | |
| `SubscriptionCancellationRequests` | `Note?` (Manager free-text ≤500), `RequestedByUserId?`, `TramiteId`, `StoreId` | Merchant Manager | **Controller** | Disp. 954/2025 art. 5 acuse / self-service cancel request log (#745) | Contract / legal duty (hypothesis) | **Excluded from 90-day operational purge** (#745 B2 / Legal); destroy only via audited long-retention path with related constancia | Never log `Note`; never copy `Note` into constancia `ContentBody`; future admin UI must HTML-encode on output |
| `SubscriptionConstancias` | `TramiteId`, `StoreId`, `ContentBody` (template output only), `Kind`, channel/status, `DecidedAt`, `EffectiveAt`, `RetainUntil`, `LegalHold` | Merchant Manager (via cancel) — consumer contact is `RequestedByUserId` on the linked cancel request | **Controller** | Ley 24.240 art. 10 ter constancia fehaciente record (#745 B2) | Legal duty (hypothesis) | **RetainUntil** = ART(`CreatedAt`)+5y; may only move later to GREATEST with linked fiscal FYE+10y; **LegalHold** blocks destruction; **excluded from 90-day operational purge** | Delivery facts → #1180 SubscriptionConstanciaDeliveries (#1005 + counsel); `ContentBody` from controlled template only — never Manager `Note`; never invent legal prose in logs; masked contact when delivery is wired |
| `SubscriptionConstanciaDeliveries` | `ConstanciaId`, `StoreId`, `Channel`, `Outcome`, `MessageType`, `OccurredAt`, optional `EmailSendRecordId` | Merchant Manager (same data subject as the linked constancia) | **Controller** | Delivery outcomes of the acuse and of the constancia (append-only), by email or through the “Mi suscripción” view | Legal duty (hypothesis), that of the constancia (Ley 24.240 art. 10 ter) | Aligned with the linked constancia; SELECT/INSERT only for the application role | No raw email; when the channel is email, a reference to `EmailSendRecords` |
| `EmailSendRecords` | `StoreId`, `IdempotencyKey`, `MessageType`, `MaskedTo`, `Status`, `ProviderMessageId`, `ErrorCode` | Recipient of the email, only as a masked address | **Controller** | Ledger of transactional email sends (idempotency and delivery status) | Contract / audit duty (hypothesis) | Operational; no DELETE or TRUNCATE for the application role; **TODO:** retention period not fixed in code | Never the body or a raw email; designated outbound provider: Resend (`sa-east-1` / São Paulo, Brazil; #98) |
| `SubscriptionCharges` / `SubscriptionInvoiceHooks` | Amounts, provider payment ids, `StoreId` | Merchant | **Controller** | SaaS charges / Factura C hook | Contract / tax (hypothesis) | 10-year fiscal archive (policy) | |
| `PlatformSubscriptionInvoices` / `PlatformSubscriptionCreditNotes` | `DocNro` (receiver CUIT/DNI), `ReceiverName?`, `ReceiverIvaCondition?`, fiscal XML (`Arca*Xml`, `LastConsultResponseXml`), CAE | Merchant (receiver of platform Factura C / NC) | **Controller** | Platform Factura C / credit notes (**ARCA** recipient) | Ley 25.326 art. 5 inc. 2 b) (legal obligation) + tax (Ley 11.683 / RG ARCA) | FYE+10y (CCyC 328, Ley 11.683 art. 56, Dec. 1397/79 art. 48) | Tenant-scoped; XML sanitized before store (strip WSAA Token/Sign; `DtdProcessing.Prohibit`); never expose XML on tenant APIs |
| `PlatformSubscriptionInvoiceAttempts` | Attempt XML (contains receiver CUIT/DNI + name via SOAP body), `ReasonCode`, `AttemptedCbteNro`, `AttemptKey`, `StoreId`, `RetainUntil`, `LegalHold` | Merchant (linked invoice) | **Controller** | Append-only ARCA issue/consult audit (#974 M1); **ARCA** is a recipient of the underlying WSFE traffic | Ley 25.326 art. 5 inc. 2 b) + tax (Ley 11.683 / RG ARCA) | FYE+10y (CCyC 328, Ley 11.683 art. 56, Dec. 1397/79 art. 48); never-reached attempts stay 10y with Rejected invoice as numbering audit | SELECT/INSERT only; excluded from 90-day store purge; long purge DEFINER-only (flags off); Token/Sign stripped + XXE-safe parse before store |
| `PlatformSubscriptionCreditNoteAttempts` | Attempt XML (contains receiver CUIT/DNI + name via SOAP body), `ReasonCode`, `AttemptedCbteNro`, `AttemptKey`, `StoreId`, `RetainUntil`, `LegalHold` | Merchant (linked credit note) | **Controller** | Append-only ARCA issue/consult audit for credit notes (#974 M6c); **ARCA** is a recipient of the underlying WSFE traffic | Ley 25.326 art. 5 inc. 2 b) + tax (Ley 11.683 / RG ARCA) | FYE+10y (CCyC 328, Ley 11.683 art. 56, Dec. 1397/79 art. 48); never-reached attempts stay 10y with Rejected credit note as numbering audit | SELECT/INSERT only; excluded from 90-day store purge; long purge DEFINER-only (flags off); Token/Sign stripped + XXE-safe parse before store |
| `MercadoPagoOAuthStates` | `StoreId`, `UserId`, hashes | Staff authorizing MP | **Controller** | OAuth flow | Service | Short TTL | |
| `WebhookEvents` | `RawPayload` (**may contain PII**), `StoreId?` | Varies | Controller / Processor by event | MP webhook inbox | Service / security | **TODO (surprise):** no documented RawPayload purge | |
| `CashShifts` / `CashTransactions` | Cashier / approver ids, notes | Staff | **Controller** | POS cash | Service | With store | |
| `OrderAttentionHistory` | Resolver user id, reasons | Staff / ops | **Controller** | Paid-order attention | Service / security | **KEEP** for 90-day operational purge (#1003 / #1087); long retention deferred | |

Catalog tables are omitted unless free-text fields hold PII (**TODO product**).

---

## Own databases vs Merchant databases (AAIP filing)

| Suggested TAD grouping | Who registers (provisional) |
|---|---|
| Marketplace shopper accounts + addresses + sessions | ArggonStores as **controller** |
| Store staff + store + SaaS subscription/billing | ArggonStores as **controller** |
| POS customers, storefront orders, Merchant sales | **Merchant** as controller; ArggonStores **processor** (DPA) |
| Must the processor also declare? | **TODO (lawyer)** |

---

## Security measures (AAIP Res. 47/2018 reference)

Recommended catalogue (not a substitute for art. 9). Honest status in [Annex A §A.5](data-processing-annex.md) and ADR-0008 (**Accepted**). **TODO (security):** evidence pack for the AAIP filing.

---

## Engineering surprises / gaps

Same list as the Spanish inventory: Merchant export shipped (#1002 / #1023; follow-ups #1025 / #1029), click-wrap persistence shipped (#1004 / `MerchantAgreementAcceptances`), 90-day purge job present (#1003; `OperationalPurgeEnabled=false` / dry-run by default; Acceptances excluded), email provider (#1005), webhook payload retention, shopper export/delete shipped (JSON export from the profile; deletion anonymizes the account, the orders, the carts and the withdrawal requests, keeping fiscal records anonymized), AAIP number (**TODO #741**); the CUIT holder is defined (#739).

---

## Open questions for counsel

1. Exact TAD “database” grouping (one per functional domain vs a single “ArggonStores” base).
2. Field-by-field legal basis (arts. 5–6) for optional phone, notes and device fingerprint.
3. Whether the processor must also appear in the Registry besides the Merchant controller.
4. **TODO abogado (Legal owner, #1072):** confirm retention of `MerchantAgreementAcceptances` (~5 years after the commercial relationship ends; CCyC art. 2560 provisional) before production reliance.
5. **TODO abogado (Legal owner, #1072):** confirm legal basis for Acceptances (inventory still marks “SaaS contract / consent evidence” as hypothesis) before production reliance.
