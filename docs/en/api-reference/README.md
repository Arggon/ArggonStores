# ArggonStores HTTP API reference

> Status: first version (issue #902). Describes only what the code on `dev` does. Anything we haven't verified is a **TODO**.
> Spanish version (primary): [docs/es-AR/referencia-api/indice.md](../../es-AR/referencia-api/indice.md).

This reference is an **endpoint map** grouped by controller: method, route, authentication, role, store scope and rate limit. Exact DTO shapes are left for a second pass (see [Follow-ups](#follow-ups)). With a local dev environment, Swagger UI is available in Development only (`src/api/ArggonStores.Api/Program.cs:597-600`).

## How to read the tables

- **Auth**
  - `anonymous`: `[AllowAnonymous]`.
  - `staff`: staff JWT. The default policy rejects customer tokens (`Program.cs:369-384`).
  - `Manager`, `Cashier`: staff JWT roles.
  - `customer`: `Customer` policy (customer `SubjectType` claim, `Program.cs:374`).
- **Store**: `[RequireStore]` (`Filters/RequireStoreAttribute.cs:10-38`). The token must carry the user's store, otherwise **403**. If the route has the named parameter (`storeId` by default, or `id` where noted), it must be your store, otherwise **403**. Skipped on anonymous endpoints.
- **Limit**: policy from `RateLimiting/RateLimiterPolicyExtensions.cs` (see [Rate limits](#rate-limits)). "—" means no endpoint-specific policy.

## Staff authentication — `AuthController` (`src/api/ArggonStores.Api/Controllers/AuthController.cs`)

| Method | Route | Auth | Limit | Line |
|---|---|---|---|---|
| POST | /api/auth/login | anonymous | Login | :34-37 |
| POST | /api/auth/refresh | anonymous | SessionRefresh | :51-54 |
| POST | /api/auth/logout | anonymous | Login | :85-88 |

## Customer account — `AccountController` (`src/api/ArggonStores.Api/Controllers/AccountController.cs`)

| Method | Route | Auth | Limit | Line |
|---|---|---|---|---|
| POST | /api/account/register | anonymous | Register | :57-61 |
| POST | /api/account/login | anonymous | Login | :67-71 |
| GET | /api/account/antiforgery/token | anonymous | Antiforgery | :82-85 |
| POST | /api/account/refresh | anonymous | SessionRefresh | :110-114 |
| POST | /api/account/logout | customer | Login | :138-142 |
| GET | /api/account/me | customer | AuthenticatedApi | :152-155 |
| PUT | /api/account/profile | customer | AuthenticatedApi | :164-168 |
| POST | /api/account/change-password | customer | AuthenticatedApi | :192-196 |
| GET | /api/account/addresses | customer | AuthenticatedApi | :211-214 |
| POST | /api/account/addresses | customer | AuthenticatedApi | :223-227 |
| PUT | /api/account/addresses/{id} | customer | AuthenticatedApi | :236-240 |
| DELETE | /api/account/addresses/{id} | customer | AuthenticatedApi | :249-253 |
| PUT | /api/account/addresses/{id}/default | customer | AuthenticatedApi | :262-266 |
| GET | /api/account/orders?page=1&pageSize=20 | customer | AuthenticatedApi | :277-280 |
| GET | /api/account/orders/{orderId} | customer | AuthenticatedApi | :294-297 |
| POST | /api/account/orders/{orderId}/payment-preference | customer | AuthenticatedApi | :313-317 |

## Cash drawer — `CashController` (`src/api/ArggonStores.Api/Controllers/CashController.cs`, staff at class level, :14)

| Method | Route | Role | Line |
|---|---|---|---|
| POST | /api/cash/start-shift | Cashier, Manager | :50-52 |
| POST | /api/cash/end-shift | Cashier, Manager | :69-71 |
| POST | /api/cash/pay-in | Cashier, Manager | :91-93 |
| POST | /api/cash/pay-out | Cashier, Manager | :113-115 |
| GET | /api/cash/current-shift | Cashier, Manager (200 with shift, 204 without) | :138-142 |
| GET | /api/cash/shifts | Manager | :150-152 |
| GET | /api/cash/shifts/pending-reconciliation | Manager | :161-163 |
| POST | /api/cash/shifts/{id}/approve | Manager | :172-174 |
| POST | /api/cash/shifts/{id}/adjust | Manager | :197-199 |
| GET | /api/cash/shifts/{id}/report | Cashier, Manager | :222-224 |

No `[RequireStore]` and no endpoint-specific limit. TODO: confirm where store scoping is enforced (cash service).

## POS sales — `SalesController` (`src/api/ArggonStores.Api/Controllers/SalesController.cs`, staff + `[RequireStore]`, :21-22)

| Method | Route | Role | Limit | Line |
|---|---|---|---|---|
| POST | /api/sales | staff | — | :48-49 |
| GET | /api/sales | Manager | — | :90-92 |
| GET | /api/sales/stats | Manager, Cashier | — | :106-108 |
| GET | /api/sales/{id} | staff | — | :117-118 |
| GET | /api/sales/{id}/receipt (PDF) | staff | — | :136-137 |
| POST | /api/sales/receipt-preview (PDF) | staff | — | :157-158 |
| GET | /api/sales/by-external-id/{externalId} | staff | — | :183-184 |
| POST | /api/sales/{id}/void | Manager | — | :202-204 |
| POST | /api/sales/card-payment | staff | — | :235-236 |
| POST | /api/sales/payment-preference | staff | PaymentPreference | :362-365 |
| GET | /api/sales/mercadopago-config | staff | — | :427-429 |

## Products — `ProductsController` (`src/api/ArggonStores.Api/Controllers/ProductsController.cs`, staff + `[RequireStore]`, :15-16)

| Method | Route | Role | Line |
|---|---|---|---|
| GET | /api/products | staff | :36 |
| GET | /api/products/barcode/{barcode} | staff | :51 |
| GET | /api/products/{id} | staff | :64 |
| POST | /api/products | Manager | :77-78 |
| PUT | /api/products/{id} | Manager | :96-97 |
| DELETE | /api/products/{id} | Manager | :124-125 |
| GET | /api/products/top-selling | staff (403 without store) | :146-150 |
| GET | /api/products/catalog?page&pageSize | staff | :156-163 |

`catalog` is the platform-wide catalog (not filtered by store, `:160`).

## Categories — `CategoriesController` (`src/api/ArggonStores.Api/Controllers/CategoriesController.cs`, staff, :12)

| Method | Route | Role | Line |
|---|---|---|---|
| GET | /api/categories | staff | :27-28 |
| POST | /api/categories | Manager | :37-39 |
| GET | /api/categories/{id} | staff | :66-67 |
| PUT | /api/categories/{id} | Manager | :79-81 |
| DELETE | /api/categories/{id} | Manager | :111-113 |

No `[RequireStore]`. TODO: confirm whether categories are global or per store (`CategoryService`).

## Store customers — `CustomersController` (`src/api/ArggonStores.Api/Controllers/CustomersController.cs`, staff + `[RequireStore]`, :13-14)

| Method | Route | Role | Line |
|---|---|---|---|
| GET | /api/customers?search= | Manager | :26-28 |
| GET | /api/customers/lookup?q= | Manager, Cashier | :35-37 |
| GET | /api/customers/{id}/history | Manager | :44-46 |
| GET | /api/customers/{id} | Manager | :53-55 |
| POST | /api/customers | Manager | :62-64 |
| PUT | /api/customers/{id} | Manager | :78-80 |
| DELETE | /api/customers/{id} | Manager | :94-96 |

## Dashboard and reports

| Method | Route | Auth | File:line |
|---|---|---|---|
| GET | /api/dashboard/stats | Manager + `[RequireStore]` | DashboardController.cs:11-25 |
| GET | /api/reports?from&to (DateOnly) | Manager + `[RequireStore]` | ReportsController.cs:13-28 |

## Stores — `StoresController` (`src/api/ArggonStores.Api/Controllers/StoresController.cs`, staff + `[RequireStore]`, :24-25)

| Method | Route | Role / scope | Limit | Line |
|---|---|---|---|---|
| GET | /api/stores | Manager (returns **all** stores, see [Security](#security-observations)) | — | :63-69 |
| GET | /api/stores/{id} | staff, `id` = your store | — | :71-73 |
| GET | /api/stores/{id}/settings | staff, `id` = your store | — | :82-84 |
| PUT | /api/stores/{id}/settings | Manager, `id` = your store | — | :95-98 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/authorize | Manager, `id` = your store | AuthenticatedApi | :128-132 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/start?ticket= | anonymous (uses ticket) | PublicRead | :165-168 |
| GET | /api/stores/settings/mercadopago/oauth/callback | anonymous | PublicRead | :196-199 |
| GET | /api/stores/subdomain/{subdomain} | staff | — | :264-265 |
| POST | /api/stores | Manager | — | :274-276 |
| POST | /api/stores/register | anonymous (store sign-up) | Register | :292-295 |
| PUT | /api/stores/{id} | Manager, `id` = your store | — | :312-315 |
| DELETE | /api/stores/{id} | Manager, `id` = your store | — | :327-330 |
| GET | /api/stores/{storeId}/version | staff, your store | — | :339-340 |
| GET | /api/stores/{storeId}/products | staff, your store | — | :346-347 |
| POST | /api/stores/{storeId}/products | Manager, your store | — | :359-361 |
| DELETE | /api/stores/{storeId}/products/{productId} | Manager, your store | — | :373-375 |
| GET | /api/stores/{storeId}/inventory | staff, your store | — | :384-385 |
| GET | /api/stores/{storeId}/inventory/{productId} | staff, your store | — | :391-392 |
| PUT | /api/stores/{storeId}/inventory/{productId} | Manager, your store | — | :401-403 |
| PUT | /api/stores/{storeId}/products/{productId}/price | Manager, your store | — | :415-417 |
| GET | /api/stores/{storeId}/products/{productId}/price-history | Manager, your store | — | :439-441 |

## Online storefront — `StorefrontController` (`src/api/ArggonStores.Api/Controllers/StorefrontController.cs`)

| Method | Route | Auth | Limit | Line |
|---|---|---|---|---|
| GET | /api/storefront/products | anonymous (cached) | PublicRead | :65-71 |
| GET | /api/storefront/products/{id}?subdomain= | anonymous | PublicRead | :89-92 |
| GET | /api/storefront/categories?subdomain= | anonymous (cached) | PublicRead | :104-110 |
| GET | /api/storefront/carts/{id}?subdomain= | anonymous | PublicRead | :122-125 |
| POST | /api/storefront/carts | anonymous | Cart | :153-160 |
| DELETE | /api/storefront/carts/{id}?subdomain= | anonymous | Cart | :201-204 |
| POST | /api/storefront/orders?subdomain= | anonymous | Order | :288-291 |
| GET | /api/storefront/orders/status | anonymous (order token) | PublicRead | :378-381 |
| POST | /api/storefront/orders/{orderId}/payment-preference | anonymous (order token) | StorefrontPaymentPreference | :409-412 |
| GET | /api/storefront/orders | Manager, Cashier | — | :465-467 |
| GET | /api/storefront/orders/{id} | Manager, Cashier | — | :367-369 |
| GET | /api/storefront/orders/attention-count | Manager, Cashier | — | :489-491 |
| GET | /api/storefront/orders/{id}/attention-history | Manager, Cashier | — | :506-508 |
| POST | /api/storefront/orders/{id}/attention/resolve | Manager | — | :519-521 |
| PUT | /api/storefront/orders/{id}/status | Manager, Cashier | — | :560-562 |

No controller-level `[RequireStore]`. TODO: document how the store is resolved (subdomain via `SubdomainMiddleware` or claim) and the order-token header.

## Public and marketplace

| Method | Route | Auth | Limit | File:line |
|---|---|---|---|---|
| GET | /api/public/stores | anonymous (cached) | PublicRead | PublicController.cs:18,58-62 |
| GET | /api/public/stores/{subdomain} | anonymous (cached) | PublicRead | PublicController.cs:18,38-39 |
| GET | /api/marketplace/search?query&lat&lng&page=1&pageSize=20 | anonymous; 400 if `query` is missing | PublicRead | MarketplaceController.cs:26-40 |
| GET | /api/marketplace/products/{productId}/stores | staff | — | MarketplaceController.cs:43-48 |
| GET | /api/config/features | anonymous | — | FeaturesConfigController.cs:16-29 |

## Mercado Pago webhooks

| Method | Route | Auth | Limit | File:line |
|---|---|---|---|---|
| POST | /api/webhooks/mercadopago | anonymous, signature-validated; body max 64 KB (413) | Webhook | MercadoPagoWebhookController.cs:15-63 |
| GET | /api/webhooks/events/failed?take= | Manager + `[RequireStore]` | — | WebhookEventsAdminController.cs:12-31 |
| POST | /api/webhooks/events/{id}/requeue | Manager + `[RequireStore]` | — | WebhookEventsAdminController.cs:12-14,61-62 |

## Errors

- **Domain errors** (`Extensions/ErrorHttpMapper.cs:9-63`): Conflict → **409** with text; NotFound → **404** with no body; Validation → **400**. A coded validation error returns RFC 9457 ProblemDetails with a `code` extension plus extra metadata; an uncoded one returns plain text (backward compatibility). Anything else → **500** with text.
- **Unhandled exception** (`Program.cs:560-583`): **500** with `{ "error": "Internal Server Error", "statusCode": 500, "traceId": "..." }`.
- **401/403**: missing token or role → standard ASP.NET 401/403; `[RequireStore]` → 403.

## Rate limits

Per IP except StorefrontPaymentPreference. Defaults can be overridden by configuration (`RateLimiterPolicyExtensions.cs:166-173`). When exceeded the response is **429** with a `Retry-After` header and body `{ "error": "Demasiados intentos. Intentá nuevamente en N segundos|minutos", "retryAfter": N }` (:117-151). The message is in Spanish.

| Policy | Default | Line |
|---|---|---|
| Login | 5 per 15 min (fixed window) | :40-41 |
| SessionRefresh | 60 per 60 s (sliding) | :53-54 |
| Register | 10 per 15 min (fixed) | :56-57 |
| PaymentPreference | 30 per 15 min (fixed) | :59-60 |
| Cart | 60 per 15 min (fixed) | :62-63 |
| Order | 10 per 60 s (sliding) | :67-68 |
| StorefrontPaymentPreference | per order token 10/60 s and per IP 30/15 min (chained) | :75-80, :288-296 |
| Antiforgery | 60 per 60 s (sliding) | :91-92 |
| PublicRead | 100 per 60 s (sliding) | :98-99 |
| AuthenticatedApi | 100 per 15 min (fixed) | :103-104 |
| Webhook | 100 per 60 s (sliding) | :114-115 |

## Security observations

Flagged for review; they don't change what the code does today.

1. `GET /api/stores` (`StoresController.cs:63-69`) calls `GetAllAsync` with no store filter: any Manager with a store sees every store on the platform (`StoreSummaryDto`). Already raised in PR #909.
2. `GET /api/stores/subdomain/{subdomain}` (`:264-271`) has no `ParameterName`: any staff user can read another store's full `StoreDto` by subdomain. TODO: compare with `/api/public/stores/{subdomain}`.
3. `POST /api/stores` (`:274-276`) lets a Manager create another store. TODO: confirm intent.
4. `CashController`, `CategoriesController`, the staff endpoints of `StorefrontController` and `MarketplaceController` have no `[RequireStore]`. TODO: verify the services filter by the token's store.
5. `POST /api/auth/logout` is anonymous; it relies on the refresh token in the body being valid (`AuthController.cs:85-88`).

## Follow-ups

- TODO: request/response DTO shapes per endpoint (in `src/shared` and the API contracts). Consider generating them from OpenAPI/Swagger instead of writing them by hand (open question in issue #902).
- TODO: per-endpoint status codes beyond the general mapping.
- TODO: confirm whether the Postman collection in `postman/` is current.
