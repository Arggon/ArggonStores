# Platform admin guide

> English mirror of [docs/es-AR/guia-admin/indice.md](../../es-AR/guia-admin/indice.md), the source of truth. Describes what the code does today on `master`.

This guide is for people who run ArggonStores as a platform, not for store owners. For day-to-day store use, see the [user guide](../user-guide/README.md).

## 0. Platform model

- **Dual licensing:** the code is Open Source under **GNU AGPL-3.0**, with a [Commercial License](../../../COMMERCIAL-LICENSE.md) for white-label, closed forks and SLA support ([ADR-0017](../../adr/0017-open-source-free-merchant-model.md)).
- **Free for merchants:** on the official cloud (`arggonstores.com`) stores pay **0 ARS/month and 0% commission**; `Billing:SubscriptionsEnabled` stays `false` for merchants. Mercado Pago payments go straight to each store's own account with no custody of funds.
- **Two deployment modes** ([ADR-0018](../../adr/0018-self-hosted-cloud-federation.md)): `Cloud` (marketplace + storefront) and `SelfHosted` (own POS + storefront, federated to the official cloud). Configuration is exposed at `GET /api/config/features`.

## 1. Platform administrator (PlatformAdmin)

- Store staff roles are still two: **Cashier** and **Manager** (`src/api/ArggonStores.Domain/Enums/UserRole.cs`). Online shoppers use the `Customer` policy.
- **PlatformAdmin is not a store role: it is a separate authentication** (scheme and policy `PlatformAdmin` in `src/api/ArggonStores.Api/Auth/PlatformAdmin/`). Authorization is resolved from a **Microsoft Entra security group** emitted as the `groups` claim by the admin app; there are no local platform users or passwords ([runbook `platformadmin-entra.md`](../../runbooks/platformadmin-entra.md)).
- Sensitive actions require a **recent step-up** (policy `RequireRecentStepUp`, 15 minutes, using `auth_time` / `amr` / `acrs`).
- **There are no `/admin` pages in the web app.** Today the platform surface is API-only, under `api/platform-admin` (`src/api/ArggonStores.Api/Controllers/PlatformAdminController.cs`):

| Endpoint | Purpose |
|---|---|
| `GET /api/platform-admin/ping` | Check that platform authentication works. |
| `POST /api/platform-admin/step-up-check` | Verify step-up before a sensitive action. |
| `PUT /api/platform-admin/products/{id}` | Edit products of the platform's master catalog. |
| `POST /api/platform-admin/stores/{storeId}/operational-purge-authorizations` | Authorize the operational purge of a store. |
| `GET …/billing/invoice-hooks/needs-receptor` · `POST …/requeue-with-date` · `POST …/close-not-invoiceable` | B2B billing hook operations (behind `Billing:PlatformInvoiceOpsEnabled`). |

- `admin` remains a reserved subdomain no store can take (`StoreSubdomain.cs`).

## 2. Store sign-up

- **Sign-up is closed for now.** While the Merchant Agreement and its DPA are drafts, the default-off switch `MerchantAgreement:Published` (env `MerchantAgreement__Published`) stays off. `POST /api/stores/register` then refuses every sign-up with 400 `MerchantAgreement.SelfSignupClosed` and writes nothing, and `POST /api/stores/{id}/agreement-acceptance` refuses with 400 `MerchantAgreement.AcceptanceClosed`. Who may turn it on, the approval chain and the read-back: [`docs/runbooks/merchant-agreement-published-gate.md`](../../runbooks/merchant-agreement-published-gate.md).
- **Once it's open, there is no approval.** Anyone who accepts the Terms and DPA can register a store with `POST /api/stores/register`, no sign-in needed (`StoresController.cs`). The store is active as soon as it's created.
- Sign-up is rate limited to 10 attempts per 15 minutes (`RateLimiterPolicyExtensions.cs`).
- Store creation only goes through `/register`. `POST /api/stores` was removed, so a signed-in Manager can't create extra stores.
- **Self-hosted instances** do not go through `/register`. They register from their own server with `POST /api/federation/register`, which validates the public storefront URL (SSRF guard) and returns an `InstanceId` + `ApiKey`. The record lands in `FederatedStore` and is kept current with `PUT /api/federation/stores/{instanceId}/catalog` ([`SELF_HOSTING.md`](../../../SELF_HOSTING.md)).

## 3. Deactivating a store

- There is no platform-side suspension. The only option is `DELETE /api/stores/{id}`, usable only by a **Manager of that same store** (`StoresController.cs`).
- It deletes nothing; it marks the store inactive (`StoreService.cs`, `Store.cs`).
- An inactive store disappears from the marketplace (`MarketplaceSearchRepository.cs`) and its online store is not found (`StorefrontController.cs`).
- Neither the app nor the API can reactivate it.
- **Data deletion:** operational purge (retention) and shopper account deletion exist (`OperationalPurgeService`, `DELETE /api/account/me`); the platform only **authorizes** purges through `operational-purge-authorizations`.

## 4. Plans, store billing and limits

- **There are no plans or store charges today.** The billing domain (`Application/Billing/`, `Infrastructure/Billing/`, bands `B0`–`B4`, the 3-month trial, constancias) **exists in the code but is switched off** with `Billing:SubscriptionsEnabled = false` (ADR-0017). It is kept for B2B invoicing to distributors and brands.
- `GET /api/public/billing/plans` returns the catalog with `SubscriptionsEnabled = false`, and `/marketplace/planes` shows the free, Open Source model.
- Mercado Pago payments go straight to each store's own account (see the user guide's Mercado Pago chapter).

## 5. Platform catalog

- Every product and category is owned by either a store (`Store`) or the platform (`Platform`) (`OwnerType.cs`).
- No store can edit or delete platform rows; the API returns 403 (`ProductService.cs`, `CategoryService.cs`).
- **They can be edited from the platform** with `PUT /api/platform-admin/products/{id}` (PlatformAdmin auth + step-up). Platform categories still only change through a migration or in the database.
- Self-hosted instances consume the master catalog with `GET /api/federation/catalog/master`.

## 6. Staff users

- Cashiers and managers can't be added in the app (user guide, chapter 3, section 9).
- An inactive user can't sign in (`AuthController.cs`), but no screen deactivates one.

TODO: adding, removing and changing the role of staff.

## 7. Payments that don't go through (webhooks)

- Failed Mercado Pago webhooks are listed and requeued with `GET /api/webhooks/events/failed` and `POST /api/webhooks/events/{id}/requeue` (`WebhookEventsAdminController.cs`).
- They are **per store**: the store's Manager uses them and only sees that store's events. Events with no store aren't visible to anyone through the API.
- Automatic reconciliation against the Mercado Pago API (`MercadoPagoOrderReconcileService`) sits behind `Reconcile:Enabled`, off by default ([`mp-order-reconcile.md`](../../runbooks/mp-order-reconcile.md)).

TODO: how the platform reviews events with no store.

## 8. Operations: deploys, migrations and support

Not repeated here. Follow the runbooks:

- [Migrations before a prod deploy](../../runbooks/migrate-before-deploy.md)
- [Catalog ownership migration](../../runbooks/catalog-ownership-migration.md)
- [Payment id backfill](../../runbooks/backfill-payment-ids.md)
- [Support playbook](../support/playbook.md)
- [Federated self-hosting](../../../SELF_HOSTING.md)

Any prod change needs the platform owner's explicit OK and a verified backup, as the runbooks say.

## 9. Open items

TODO: platform-side store suspension/reactivation, review of new sign-ups, web pages for platform administration, and staff management.
