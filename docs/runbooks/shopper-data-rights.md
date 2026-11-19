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
  (customer id/email), refresh tokens/sessions, and the buyer identity on past orders (name, email,
  phone, shipping address, notes, guest order token).
- **What is kept, anonymized:** order financial data (totals, items, status, payments) for accounting,
  claims and legal retention; click-wrap acceptance evidence (IP/User-Agent/version/hash) for 5 years
  per `/privacy`; merchant fiscal records for 10 years belong to the Merchant/Annex A.
- **After deletion:** the account is an inactive tombstone; the buyer is notified that the account was
  deleted (no marketing). Do not recreate or re-link the identity.

## Response templates (post-counsel review)

- Acknowledge: request received, claim reference, deadline and channel.
- Access: data-set attached/referred to the self-service export.
- Rectification: what changed; or why not (with basis).
- Suppression: blocked (active order, explain next step) or completed (scope + retained anonymized data).
- Escalation: inform that the data subject may file a complaint with the AAIP if the response is
  unsatisfactory (agency text already published on `/privacy`).

## Related

- Self-service implementation: `GET /api/account/me/export`, `DELETE /api/account/me`,
  `/account/profile` sections “Mis datos” / “Eliminar mi cuenta” (#742).
- `/privacy` draft-2, `task-privacy-draft2-consent-notice`, `task-742-shopper-data-export-delete`.
- Nothing here authorizes publication of any legal text; publication stays behind counsel.
