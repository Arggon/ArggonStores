# Shopper data-subject rights (ARCO) — operational procedure

> Internal operations runbook for **marketplace shopper** data-subject requests under Ley 25.326
> arts. 14-16 and the `/privacy` draft-2. Research-based procedure, **not legal advice**; counsel
> review pending. It complements the self-service features (profile JSON export / account deletion,
> #742): the automated path is preferred, this runbook covers manual requests that arrive through
> `hola@arggonstores.com` / `/contact` or that the product cannot complete.

## Scope and roles

- **Platform-own databases** (shopper accounts, addresses, cross-store order history): ArggonStores
  is controller; this procedure applies.
- **Merchant end-customer data** (POS customer lists, storefront orders owned by a Merchant):
  the Merchant is controller and ArggonStores processor under Annex A — the data subject is
  referred to the Merchant first; ArggonStores assists within product capabilities.

## Intake

1. Request received at `hola@arggonstores.com` or `/contact`; log it (date, channel, account email,
   right requested) in the support tracker **without** storing more personal data than needed.
2. Verify identity reasonably: request from the account email, plus at least one corroborating
   datum already on the account (order id / phone). Do not ask for more than necessary.
3. Reply acknowledging receipt with the claim reference and the applicable deadline.

## Rights and deadlines

| Right | Legal basis | Deadline | How |
|---|---|---|---|
| Access (copy of data) | Ley 25.326 art. 14 | **10 calendar days** from the authenticated request | Self-service: `/account/profile` → “Descargar mis datos” (JSON). Manual: generate the same data set and send it to the verified address. |
| Rectification / update | Ley 25.326 art. 16 | **5 business days** | Self-service profile/addresses; manual correction by the support owner. |
| Suppression (account deletion) | Ley 25.326 art. 16 | **5 business days** | Self-service: `/account/profile` → “Eliminar mi cuenta” (password + email confirmation). Manual: run the same anonymization path under supervision. |

## Suppression rules

- **Blocked while an order is in flight** (`PendingPayment` or `Paid`): suppression does not proceed
  while there are obligations/third-party rights in flight (art. 16.5). Reply explaining that the
  account can be deleted after the order completes or is cancelled, and offer help to resolve it.
- **What is erased:** account identity (email/name/phone/password), saved addresses, cart identity
  (customer id/email), refresh tokens/sessions, the buyer identity on past orders (name, email,
  phone, shipping address, notes, guest order token) and the shopper's consents to the
  international transfer (see below), because those rows keep the IP address and the user agent.
- **What is kept, anonymized:** order financial data (totals, items, status, payments) for accounting,
  claims and legal retention; click-wrap acceptance evidence (IP/User-Agent/version/hash) for 5 years
  per `/privacy`; merchant fiscal records for 10 years belong to the Merchant/Annex A.
- **After deletion:** the account is an inactive tombstone; the buyer is notified that the account was
  deleted (no marketing). Do not recreate or re-link the identity.

## Guest orders (orders placed without an account)

- **Identity verification:** requests must present the guest `orderId` and buyer `email` (trimmed,
  case-insensitive match against `EcommerceOrder.CustomerEmail`). Only orders placed without an
  account (`CustomerId IS NULL`) and not yet anonymized are eligible. Unknown order IDs, mismatched
  or empty emails, already-anonymized orders, and account-owned orders all return a uniform `404`
  (`No encontramos un pedido con esos datos.`) so existence and account ownership cannot be probed.
- **Strict anonymous rate limiting:** both endpoints are `[AllowAnonymous]` and guarded by
  `RateLimitPolicies.GuestDataRights` (`RateLimiting:GuestDataRights`, default `5` requests per
  `15` minutes per IP, shared across export and anonymization) to prevent order enumeration and
  brute-force lookups (`429 Too Many Requests` with `Retry-After`).
- **Antiforgery protection:** both endpoints enforce `[ValidateCustomerAntiforgery]`. Callers must
  first fetch a token and antiforgery cookie via `GET /api/account/antiforgery/token` (guarded by
  `RateLimitPolicies.Antiforgery`, default `60` requests per `60` seconds per IP) and send the
  token in the `X-CSRF-TOKEN` request header. Missing or invalid tokens return `400 Bad Request`
  (`{ "error": "Missing or invalid antiforgery token." }`) after rate limiting and before any
  service execution or data mutation.
- **Guest export (`POST /api/storefront/orders/guest/export`):** receives `{ "orderId", "email" }`
  in the JSON body (keeping email out of URLs and access logs) and returns a downloadable JSON file
  (`arggonstores-pedido-<orderId>.json`, `Cache-Control: no-store`) using
  `GuestOrderDataExportDto` (`arggonstores.guest-order-data-export.v1`): buyer identity, order
  details/items/payments, associated withdrawal requests, and international transfer consents
  (excluding IP, User-Agent, and SHA-256).
- **Guest anonymization (`POST /api/storefront/orders/guest/anonymize`):** receives
  `{ "orderId", "email" }` and returns `204 No Content`.
  - **Lifecycle guard:** returns `409 Conflict` without mutating data while the order is in flight
    (`PendingPayment` or `Paid`).
  - **What is erased:** buyer PII on the order (`CustomerName`, `CustomerEmail` replaced with
    `deleted-<id>@deleted.arggonstores.invalid`, `CustomerPhone`, shipping address fields, `Notes`,
    `OrderToken`), buyer PII on associated `OrderWithdrawalRequest` rows (`BuyerName`, `BuyerEmail`,
    `Reason`), and `DataTransferConsents` rows for that `OrderId` (which store `IpAddress` and
    `UserAgent`).
  - **What is kept, anonymized:** order fiscal and audit fields (`SubTotal`, `TaxTotal`, `Total`,
    `Status`, `PaymentStatus`, `PaymentMethod`, `FulfillmentMethod`, `CreatedAt`, `PaidAt`,
    `FulfilledAt`, `Items`, `PaymentTransactions`) and withdrawal audit state (`ClaimCode`,
    `Status`, `RequestedAt`, `MerchantResponseDeadlineAt`, `ResolvedAt`, `RefundedAmount`).

## International transfer consents (Ley 25.326 art. 12)

- **What they are:** the express consent of each person whose personal data the platform sends
  abroad (the hosted service runs in Brazil). The Web asks for it with an unticked, required
  checkbox on the shopper registration, on every storefront order (guest or signed-in) and on the
  store sign-up. The API answers 400 on those three operations when `dataTransferConsentVersion`
  is missing or differs from `Privacy:InternationalTransfer:TextVersion`.
- **Switch:** `Privacy:InternationalTransfer:Enabled`. It is on by default and on the hosted
  service; the self-hosting base `docker-compose.yml` sets it to `false`. With it off, the Web shows
  no checkbox and the API neither requires nor records anything.
- **Record:** one row per registration, order and store in `DataTransferConsents`: subject kind
  (account, order, store) and its id, provider, country, text version, SHA-256 of the shown text,
  locale, UTC date, IP and user agent. The application role has no `UPDATE` on the table: a row is
  never changed, and it is deleted only with its subject. Deleting the shopper account deletes the
  consents of the account and of their orders; anonymizing a guest order deletes the consent of
  that order; the operational purge deletes the consents of the orders it deletes. Otherwise, the
  consent of a guest order stays as long as the order.
- **Access:** the export lists each consent with date, text version, provider, country and subject
  kind, never the IP address nor the user agent.
- **Changing the text:** update `Provider`, `Country` or the template and raise `TextVersion` in the
  same change. Open pages that still show the old text get the 400 above and ask the person to
  reload; the rows already recorded keep the version and the hash of the text that person saw.

## Response templates (post-counsel review)

- Acknowledge: request received, claim reference, deadline and channel.
- Access: data-set attached/referred to the self-service export.
- Rectification: what changed; or why not (with basis).
- Suppression: blocked (active order, explain next step) or completed (scope + retained anonymized data).
- Escalation: inform that the data subject may file a complaint with the AAIP if the response is
  unsatisfactory (agency text already published on `/privacy`).

## Related

- Self-service implementation: `GET /api/account/me/export`, `DELETE /api/account/me`,
  `/account/profile` sections “Mis datos” / “Eliminar mi cuenta” (#742), and guest order endpoints
  `POST /api/storefront/orders/guest/export`, `POST /api/storefront/orders/guest/anonymize` (#170).
- International transfer consents: `src/api/ArggonStores.Application/Privacy/`, table
  `DataTransferConsents` (migration `20261211130000_AddDataTransferConsents`) and the consent switch
  described in `SELF_HOSTING.md`.
- `/privacy` draft-2, `task-privacy-draft2-consent-notice`, `task-742-shopper-data-export-delete`.
- Nothing here authorizes publication of any legal text; publication stays behind counsel.
