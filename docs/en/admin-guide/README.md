# Platform admin guide (draft)

> English mirror of [docs/es-AR/guia-admin/indice.md](../../es-AR/guia-admin/indice.md), the source of truth. Based on `dev` (7e1d8b83). It describes only what the code does today; **TODO** marks what is not defined or built yet (#901).

This guide is for people who run ArggonStores as a platform, not for store owners. For day-to-day store use, see the [user guide](../user-guide/README.md).

## 1. There is no platform admin role today

**The code has no PlatformAdmin role.**

- Staff roles are only **Cashier** and **Manager** (`src/api/ArggonStores.Domain/Enums/UserRole.cs:3-7`). Online shoppers use the `Customer` policy (`AccountController.cs:138`).
- Every management endpoint requires `Manager` and usually `[RequireStore]`, so it only acts on the signed-in user's own store (e.g. `StoresController.cs:312-314`).
- There are no `/admin` pages or platform endpoints. `admin` is a reserved subdomain no store can take (`StoreSubdomain.cs:26`).

TODO (#729, Gonzalo): define the platform admin role, who holds it and what it can do.

## 2. Store sign-up

- **Sign-up is closed for now.** While the Merchant Agreement and its DPA are drafts, the default-off switch `MerchantAgreement:Published` (env `MerchantAgreement__Published`) stays off. `POST /api/stores/register` then refuses every sign-up with 400 `MerchantAgreement.SelfSignupClosed` and writes nothing, and `POST /api/stores/{id}/agreement-acceptance` refuses with 400 `MerchantAgreement.AcceptanceClosed`. Who may turn it on, the approval chain and the read-back: [`docs/runbooks/merchant-agreement-published-gate.md`](../../runbooks/merchant-agreement-published-gate.md).
- **Once it's open, there is no approval.** Anyone who accepts the Terms and DPA can register a store with `POST /api/stores/register`, no sign-in needed (`StoresController.cs:443-461`). The store is active as soon as it's created (`Store.cs:38`).
- Sign-up is rate limited to 10 attempts per 15 minutes (`RateLimiterPolicyExtensions.cs:56-57`).
- Store creation only goes through `/register`. `POST /api/stores` was removed (#931), so a signed-in Manager can't create extra stores.
- The owner's step-by-step lives in the user guide (chapter 1 and the store onboarding guide).

TODO (Gonzalo): should new stores be reviewed or approved before they sell?

## 3. Deactivating a store

- There is no platform-side suspension. The only option is `DELETE /api/stores/{id}`, usable only by a **Manager of that same store** (`StoresController.cs:327-337`).
- It deletes nothing; it marks the store inactive (`StoreService.cs:303-313`, `Store.cs:186-190`).
- An inactive store disappears from the marketplace (`MarketplaceSearchRepository.cs:39`) and its online store is not found (`StorefrontController.cs:280`).
- Neither the app nor the API can reactivate it.

TODO: suspend or reactivate a store from the platform, and what happens to its open orders and cash shift.

## 4. Plans, store billing and limits

The code has no plans, subscriptions or store billing. Mercado Pago payments go straight to each store's own account (see the user guide's Mercado Pago chapter).

TODO (Gonzalo): business model (plans, free trial, fees).

## 5. Platform catalog

- Every product and category is owned by either a store (`Store`) or the platform (`Platform`) (`OwnerType.cs:13-23`).
- No store can edit or delete platform rows; the API returns 403 (`ProductService.cs:343-355`, `CategoryService.cs:92-95`).
- Nobody else can edit them in the app either; today they only change through a migration or in the database.

TODO (#729): platform catalog management once the role exists.

## 6. Staff users

- Cashiers and managers can't be added in the app (user guide, chapter 3, section 9).
- An inactive user can't sign in (`AuthController.cs:65`), but no screen deactivates one.

TODO: adding, removing and changing the role of staff.

## 7. Payments that don't go through (webhooks)

- Failed Mercado Pago webhooks are listed and requeued with `GET /api/webhooks/events/failed` and `POST /api/webhooks/events/{id}/requeue` (`WebhookEventsAdminController.cs:10-80`).
- They are **per store**: the store's Manager uses them and only sees that store's events (#730). Events with no store aren't visible to anyone through the API.

TODO: how the platform reviews events with no store.

## 8. Operations: deploys, migrations and support

Not repeated here. Follow the runbooks:

- [Migrations before a prod deploy](../../runbooks/migrate-before-deploy.md) (#734, #820)
- [Catalog ownership migration](../../runbooks/catalog-ownership-migration.md) (#729)
- [Payment id backfill](../../runbooks/backfill-payment-ids.md) (#759)
- [Support playbook](../support/playbook.md)

Any prod change needs Gonzalo's explicit OK and a verified backup, as the runbooks say.

## 9. Open items

TODO (#901): update this guide once the platform role (#729), store approval or suspension, plans and staff management exist.
