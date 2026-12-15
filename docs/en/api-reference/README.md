# ArggonStores HTTP API reference

> Status: updated for `master`. Describes what the code currently does.
> Spanish version (primary): [docs/es-AR/referencia-api/indice.md](../../es-AR/referencia-api/indice.md).

This reference is an **endpoint map** grouped by controller: method, route, authentication, role, store scope and rate limit. Request and response shapes with their status codes are in [DTO shapes and status codes](#dto-shapes-and-status-codes). With a local dev environment, Swagger UI is available in Development only (`src/api/ArggonStores.Api/Program.cs`).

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
| GET | /api/account/me | customer | AuthenticatedApi | :130 |
| GET | /api/account/me/export | customer | AuthenticatedApi | :142 |
| DELETE | /api/account/me | customer | AuthenticatedApi | :161 |
| PUT | /api/account/profile | customer | AuthenticatedApi | :178 |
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
| GET | /api/stores | Manager; returns only your own store (one-item list). 403 without a store claim, 404 if your store no longer exists | — | :63-69 |
| GET | /api/stores/{id} | staff, `id` = your store | — | :71-73 |
| GET | /api/stores/{id}/settings | staff, `id` = your store | — | :82-84 |
| PUT | /api/stores/{id}/settings | Manager, `id` = your store | — | :95-98 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/authorize | Manager, `id` = your store | AuthenticatedApi | :128-132 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/start?ticket= | anonymous (uses ticket) | PublicRead | :165-168 |
| GET | /api/stores/settings/mercadopago/oauth/callback | anonymous | PublicRead | :196-199 |
| GET | /api/stores/subdomain/{subdomain} | staff; subdomain must resolve to **your** store (404 when missing/inactive/not-yours — no existence oracle; full StoreDto incl. fiscal). Public fields: GET /api/public/stores/{subdomain} | AuthenticatedApi | :404 |
| GET | /api/stores/agreement-versions?locale= | anonymous; current Terms/DPA versions plus `selfSignupOpen` (bool, `MerchantAgreement:Published`) | PublicRead | :271 |
| GET | /api/stores/{id}/agreement-acceptance | Manager, `id` = your store; current merchant acceptance status | AuthenticatedApi | :289 |
| GET | /api/stores/{id}/agreement-acceptance/terms | Manager, `id` = your store; accepted text and version | AuthenticatedApi | :298 |
| POST | /api/stores/{id}/agreement-acceptance | Manager, `id` = your store. **Closed while `MerchantAgreement:Published` is off** (default): 400 `MerchantAgreement.AcceptanceClosed`, nothing recorded | AuthenticatedApi | :312 |
| POST | /api/stores/register | anonymous (store sign-up). **Closed while `MerchantAgreement:Published` is off** (default): 400 `MerchantAgreement.SelfSignupClosed`, nothing written. See `docs/runbooks/merchant-agreement-published-gate.md` | Register | :443-446 |
| PUT | /api/stores/{id} | Manager, `id` = your store | — | :294-297 |
| DELETE | /api/stores/{id} | Manager, `id` = your store | — | :309-312 |
| GET | /api/stores/{storeId}/version | staff, your store | — | :321-322 |
| GET | /api/stores/{storeId}/products | staff, your store | — | :328-329 |
| POST | /api/stores/{storeId}/products | Manager, your store | — | :341-343 |
| DELETE | /api/stores/{storeId}/products/{productId} | Manager, your store | — | :355-357 |
| GET | /api/stores/{storeId}/inventory | staff, your store | — | :366-367 |
| GET | /api/stores/{storeId}/inventory/{productId} | staff, your store | — | :373-374 |
| PUT | /api/stores/{storeId}/inventory/{productId} | Manager, your store | — | :383-385 |
| PUT | /api/stores/{storeId}/products/{productId}/price | Manager, your store | — | :397-399 |
| GET | /api/stores/{storeId}/products/{productId}/price-history | Manager, your store | — | :421-423 |

## Online storefront — `StorefrontController` (`src/api/ArggonStores.Api/Controllers/StorefrontController.cs`)

| Method | Route | Auth | Limit | Line |
|---|---|---|---|---|
| GET | /api/storefront/products?subdomain= | anonymous (cached) | PublicRead | :65-71 |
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

No controller-level `[RequireStore]`. The store is resolved from `subdomain` and the order token travels in `X-Order-Token` (see [DTO shapes and status codes](#dto-shapes-and-status-codes)). TODO: confirm the scope of `SubdomainMiddleware` when the token already carries a store.

## Public, images, marketplace and federation

| Method | Route | Auth | Limit | Controller |
|---|---|---|---|---|
| GET | /api/public/stores | anonymous (cached) | PublicRead | `PublicController` |
| GET | /api/public/stores/{subdomain} | anonymous (cached) | PublicRead | `PublicController` |
| GET | /api/product-images/{imageId} | anonymous (immutable, long-lived cache) | — | `ProductImagesController` |
| GET | /api/marketplace/search?query&lat&lng&page=1&pageSize=20 | anonymous (`[RequireMarketplaceEnabled]`); 400 if `query` is missing | PublicRead | `MarketplaceController` |
| GET | /api/marketplace/products/{productId}/stores | staff (`[RequireMarketplaceEnabled]`) | — | `MarketplaceController` |
| GET | /api/config/features | anonymous | — | `FeaturesConfigController` |
| POST | /api/federation/register | anonymous (`[RequireMarketplaceEnabled]`); registers a self-hosted instance | Register | `FederationController` |
| PUT | /api/federation/stores/{instanceId}/catalog | anonymous + `X-Federation-Key` header (`[RequireMarketplaceEnabled]`) | Webhook | `FederationController` |
| GET | /api/federation/catalog/master?page=1&pageSize=100 | anonymous (`[RequireMarketplaceEnabled]`) | PublicRead | `FederationController` |
| GET | /api/federation/status | Manager + `[RequireStore]` | — | `FederationController` |
| POST | /api/federation/sync | Manager + `[RequireStore]` | — | `FederationController` |

## Buyer withdrawal — `WithdrawalController` (`src/api/ArggonStores.Api/Controllers/WithdrawalController.cs`)

All endpoints return **404** while `Storefront:WithdrawalRequestsEnabled` is `false`.

| Method | Route | Auth | Limit |
|---|---|---|---|
| POST | /api/storefront/withdrawal-requests | anonymous (valid order required) | PublicRead |
| GET | /api/storefront/withdrawal-requests/{orderId} | anonymous | PublicRead |
| GET | /api/storefront/withdrawal-requests/merchant | Manager, Cashier | — |
| POST | /api/storefront/withdrawal-requests/merchant/{id}/accept | Manager, Cashier | — |
| POST | /api/storefront/withdrawal-requests/merchant/{id}/reject | Manager, Cashier | — |
| POST | /api/storefront/withdrawal-requests/merchant/{id}/refunded | Manager, Cashier | — |

## Merchant data export — `MerchantDataExportController`

| Method | Route | Auth | Limit |
|---|---|---|---|
| GET | /api/export/merchant | Manager + `[RequireStore]` | DataExport |

## Platform administration — `PlatformAdminController` (`src/api/ArggonStores.Api/Controllers/PlatformAdminController.cs`)

Requires `PlatformAdmin` (assigned Microsoft Entra security group) and `RequireRecentStepUp` policies (see [`docs/runbooks/platformadmin-entra.md`](../../runbooks/platformadmin-entra.md)).

| Method | Route | Purpose |
|---|---|---|
| GET | /api/platform-admin/ping | PlatformAdmin auth/health check |
| POST | /api/platform-admin/step-up-check | Verify recent step-up |
| PUT | /api/platform-admin/products/{id} | Edit platform master-catalog product |
| POST | /api/platform-admin/stores/{storeId}/operational-purge-authorizations | Authorize store operational purge |
| GET | /api/platform-admin/billing/invoice-hooks/needs-receptor | List parked invoice hooks (`Billing:PlatformInvoiceOpsEnabled`) |
| POST | /api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date | Requeue parked hook with date (`Billing:PlatformInvoiceOpsEnabled`) |
| POST | /api/platform-admin/billing/invoice-hooks/{hookId}/close-not-invoiceable | Close hook as not invoiceable (`Billing:PlatformInvoiceOpsEnabled`) |

## Billing and subscriptions (disabled for merchants — ADR-0017)

`Billing:SubscriptionsEnabled` defaults to **`false`** under the free-for-merchants Open Source model. These controllers remain in the codebase for future B2B distributor/brand invoicing:

| Method | Route | Auth | Controller |
|---|---|---|---|
| GET | /api/public/billing/plans | anonymous (`PublicRead`); returns `SubscriptionsEnabled = false` | `PublicBillingController` |
| GET | /api/billing/access | Manager + `[RequireStore]` | `BillingController` |
| GET | /api/billing/subscription | Manager + `[RequireStore]` | `BillingController` |
| POST | /api/billing/resubscribe-stub | Manager + `[RequireStore]` | `BillingController` |
| POST | /api/billing/subscription/baja | Manager + `[RequireStore]` | `BillingController` |
| POST | /api/billing/subscription/arrepentimiento | Manager + `[RequireStore]` | `BillingController` |
| POST | /api/billing/preapproval/start | Manager + `[RequireStore]` | `BillingController` |
| GET | /api/billing/receptor/condition-options | Manager + `[RequireStore]` | `BillingReceptorController` |
| GET / PUT | /api/billing/receptor | Manager + `[RequireStore]` | `BillingReceptorController` |
| GET | /api/billing/subscription/constancias | Manager + `[RequireStore]` (`AuthenticatedApi`) | `SubscriptionConstanciaController` |
| GET | /api/billing/subscription/constancias/{id} | Manager + `[RequireStore]` (`AuthenticatedApi`) | `SubscriptionConstanciaController` |
| GET | /api/billing/subscription/constancias/{id}/download | Manager + `[RequireStore]` (`AuthenticatedApi`) | `SubscriptionConstanciaController` |

## Mercado Pago webhooks

| Method | Route | Auth | Limit | Controller |
|---|---|---|---|---|
| POST | /api/webhooks/mercadopago | anonymous, signature-validated; body max 64 KB (413) | Webhook | `MercadoPagoWebhookController` |
| POST | /api/webhooks/mercadopago/subscription | anonymous, signature-validated (platform subscriptions) | Webhook | `PlatformMercadoPagoSubscriptionWebhookController` |
| GET | /api/webhooks/events/failed?take= | Manager + `[RequireStore]` | — | `WebhookEventsAdminController` |
| POST | /api/webhooks/events/{id}/requeue | Manager + `[RequireStore]` | — | `WebhookEventsAdminController` |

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

## DTO shapes and status codes

This section complements the endpoint map. `Request` is the JSON body type. "no body" means the endpoint does not read a body. Query parameters are summarized as `query`. `Response` is the body type when the endpoint returns JSON. `Success` and `Errors` are the codes the controller returns. The general 401, 403 and 429 from [Errors](#errors) and [Rate limits](#rate-limits) are not repeated in every row. Domain error bodies follow the mapping in [Errors](#errors).

`PaginatedResponse<T>` (`src/shared/ArggonStores.Shared/Products/Product.cs:56`) carries `Items`, `Page`, `PageSize`, `TotalCount` and `TotalPages`. Types live in `src/shared/ArggonStores.Shared`, except `ShiftQueryParameters` and `SelectProductsRequest` (`src/api/ArggonStores.Application/Stores/`) and `FeaturesConfigResponse` (`FeaturesConfigController.cs:30`).

### AuthController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| POST /api/auth/login | `LoginRequest` (`Username`, `Password`) | `LoginResponse` (`AccessToken`, `RefreshToken`, `User: UserDto`) | 200 | 401; 403 `ProblemDetails` with `code` from `StoreAccessDeniedException` |
| POST /api/auth/refresh | `RefreshRequest` (`RefreshToken`) | `RefreshResponse` (same fields as `LoginResponse`) | 200 | 401 invalid refresh, inactive user or inactive store; 403 for a Cashier without access |
| POST /api/auth/logout | `LogoutRequest` (`RefreshToken`) | no body | 200 | — |

### AccountController

Endpoints with `[ValidateCustomerAntiforgery]` return 400 with `{ "error": "Missing or invalid antiforgery token." }` when the token is missing. This applies to `register`, `login`, `refresh`, `logout`, `profile`, `change-password` and the `addresses` mutations.

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| POST /api/account/register | `CustomerRegisterRequest` (`Email`, `Password`, `FullName`, `Phone?`, `DataTransferConsentVersion?`) | `CustomerAuthResponse` (`AccessToken`, `Customer: CustomerDto`) | 200 | 400 validation (incl. missing/outdated `dataTransferConsentVersion`, returned as `{ "error": "..." }`); 409 conflict |
| POST /api/account/login | `CustomerLoginRequest` (`Email`, `Password`) | `CustomerAuthResponse` | 200 | 401 invalid credentials |
| GET /api/account/antiforgery/token | no body | `AntiforgeryTokenResponse` (`Token`, `HeaderName`) | 200 | — |
| POST /api/account/refresh | no body or `CustomerRefreshRequest` (`RefreshToken?`); also reads the cookie | `CustomerRefreshResponse` (`AccessToken`, `Customer`) | 200 | 401 invalid refresh, with `{ "error": "Invalid refresh token" }` |
| POST /api/account/logout | no body | no body | 200 | — |
| GET /api/account/me | no body | `CustomerDto` | 200 | 401 `{ "error": "Invalid customer session." }` |
| PUT /api/account/profile | `CustomerProfileUpdateRequest` (`FullName`, `Phone?`) | `CustomerDto` | 200 | 401 invalid session; 400 validation |
| POST /api/account/change-password | `CustomerChangePasswordRequest` (`CurrentPassword`, `NewPassword`) | `CustomerMessageResponse` (`Message`) | 200 | 401 invalid session; 400 wrong current password |
| GET /api/account/addresses | no body | `IReadOnlyList<CustomerAddressDto>` | 200 | 401 invalid session |
| POST /api/account/addresses | `CustomerAddressRequest` (`Label`, `Line1`, `Line2?`, `City`, `StateOrProvince`, `PostalCode?`, `IsDefault`) | `CustomerAddressDto` | 201 | 401; 400 validation or address limit |
| PUT /api/account/addresses/{id} | `CustomerAddressRequest` | `CustomerAddressDto` | 200 | 401; 400; 404 |
| DELETE /api/account/addresses/{id} | no body | `CustomerMessageResponse` (`Message = "OK"`) | 200 | 401; 404 |
| PUT /api/account/addresses/{id}/default | no body | `CustomerMessageResponse` (`Message = "OK"`) | 200 | 401; 404 |
| GET /api/account/orders?page=1&pageSize=20 | no body | `PaginatedResponse<CustomerOrderDto>` | 200 | 401 invalid session |
| GET /api/account/orders/{orderId} | no body | `CustomerOrderDetailDto` (includes `Items: EcommerceOrderItemDto` and `PaymentInReview`) | 200 | 401; 404 |
| POST /api/account/orders/{orderId}/payment-preference | no body | `PaymentPreferenceResponse` | 200 | 401; 404; 400 when the order can no longer be paid |

### CashController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| POST /api/cash/start-shift | `StartShiftRequest` (`OpeningBalance`, `Notes?`) | `CashShiftResponse` | 201 | 400 "Store not found" or cash domain error |
| POST /api/cash/end-shift | `EndShiftRequest` (`ClosingBalance`, `Notes?`) | `CashShiftResponse` | 200 | 400 cash domain error |
| POST /api/cash/pay-in | `PayInRequest` (`Amount`, `Notes?`) | `CashTransactionResponse` | 201 | 400 "Store not found" or cash domain error |
| POST /api/cash/pay-out | `PayOutRequest` (`Amount`, `Notes?`) | `CashTransactionResponse` | 201 | 400 "Store not found" or cash domain error |
| GET /api/cash/current-shift | no body | `CashShiftResponse` | 200 with shift, 204 without | 400 "Store not found" |
| GET /api/cash/shifts | `query`: `ShiftQueryParameters` (`Page`, `PageSize`, `CashierId?`, `From?`, `To?`) | `PaginatedResponse<CashShiftSummary>` | 200 | 400 "Store not found" |
| GET /api/cash/shifts/pending-reconciliation | `query`: `ShiftQueryParameters` | `PaginatedResponse<CashShiftSummary>` | 200 | 400 "Store not found" |
| POST /api/cash/shifts/{id}/approve | no body | `CashShiftSummary` | 200 | 400 "Store not found"; 401 no user |
| POST /api/cash/shifts/{id}/adjust | `AdjustShiftRequest` (`NewClosingBalance`, `Note?`) | `CashShiftSummary` | 200 | 400 "Store not found"; 401 no user |
| GET /api/cash/shifts/{id}/report | no body | `CashShiftReport` (`Shift`, `Summary`, `Transactions`) | 200 | 400; 401 no user; 403 another cashier; 404 no shift |

### SalesController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| POST /api/sales | `CreateSaleRequest` (`ExternalId`, `Items: SaleItemRequest[]`, `CashTendered`, `PaymentMethod`, `CustomerId?`) | `SaleResponse` | 201 new, 200 when `ExternalId` already exists | 400 no store, no cashier or validation; 403; 409 receipt number conflict |
| GET /api/sales | `query`: `search?`, `page`, `pageSize`, `fromDate?`, `toDate?` | `PaginatedResponse<SaleResponse>` | 200 | 403 no store |
| GET /api/sales/stats | no body | `SalesStatsResponse` | 200 | 403 no store |
| GET /api/sales/{id} | no body | `SaleResponse` | 200 | 403; 404 |
| GET /api/sales/{id}/receipt (PDF) | no body | `application/pdf` (`recibo-{ReceiptNumber}.pdf`) | 200 | 403; 404 |
| POST /api/sales/receipt-preview (PDF) | `CreateSaleRequest` | `application/pdf` (`recibo-preview.pdf`) | 200 | 400; 401 no cashier; 403 |
| GET /api/sales/by-external-id/{externalId} | no body | `SaleResponse` | 200 | 403; 404 |
| POST /api/sales/{id}/void | no body | `SaleResponse` | 200 | 400; 401; 403; 404 |
| POST /api/sales/card-payment | `CardPaymentRequest` (`Token`, `PaymentMethodId`, `Installments`, `IssuerId?`, `PayerEmail?`, `Amount`, `ExternalId`, `Items`, `CustomerId?`) | `CardPaymentResponse` (`Success`, `Sale?`, `PaymentId?`, `StatusDetail?`, `ErrorMessage?`) | 200 | 400; 401; 403; 409; 422 `ProblemDetails` with `paymentId` and `statusDetail`; 503 Mercado Pago unavailable |
| POST /api/sales/payment-preference | `PaymentPreferenceRequest` (`Amount`, `ExternalReference?`) | `PaymentPreferenceResponse` (`InitPoint`, `PreferenceId`, `PublicKey`) | 200 | 400; 401; 403; 503 |
| GET /api/sales/mercadopago-config | no body | `MercadoPagoConfig` (`Enabled`, `PublicKey`) | 200 | 403 no store |

`SaleResponse` includes `ReceiptNumber`, `CashTendered`, `ChangeGiven`, `CashierName`, `Status`, `Source?` and `PaymentMethod` (default `Cash`). `PaymentMethod` in `CardPaymentRequest` is the Mercado Pago payment method ID, not the sale payment method.

### ProductsController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/products | `query`: `search?`, `page`, `pageSize`, `categoryId?`, `includeInactive` | `PaginatedResponse<ProductDto>` | 200 | 403 no store |
| GET /api/products/barcode/{barcode} | no body | `ProductDto` | 200 | 403; 404 |
| GET /api/products/{id} | no body | `ProductDetailDto` | 200 | 403; 404 |
| POST /api/products | `CreateProductRequest` (`Barcode`, `Name`, `Price`, `UnitType`, `TaxRate`, `CategoryId`, `Perishable`, `Images?`) | `ProductDetailDto` | 201 | 400; 403 |
| PUT /api/products/{id} | `UpdateProductRequest` (same fields as `CreateProductRequest`) | `ProductDetailDto` | 200 | 400; 403; 404 |
| DELETE /api/products/{id} | no body | no body | 204 | 403; 404 |
| GET /api/products/top-selling | no body | `List<ProductDto>` (9 products) | 200 | 403 no store |
| GET /api/products/catalog?page&pageSize | `query`: `page`, `pageSize` | `PaginatedResponse<ProductCatalogDto>` | 200 | — |

`Images` uses `ProductImageInputDto` (`Id?`, `ContentType?`, `DataBase64?`). The image travels as base64 inside the JSON, not as `multipart/form-data`.

### CategoriesController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/categories | no body | `List<CategoryListDto>` (`ParentName?`, `ProductCount`) | 200 | — |
| POST /api/categories | `CreateCategoryRequest` (`Name`, `ParentCategoryId?`) | `CategoryListDto` | 201 | 400; 403 no store; 409 duplicate name; 500 |
| GET /api/categories/{id} | no body | `CategoryListDto` | 200 | 404 |
| PUT /api/categories/{id} | `UpdateCategoryRequest` (`Name`, `ParentCategoryId?`) | `CategoryListDto` | 200 | 400; 403; 404; 409; 500 |
| DELETE /api/categories/{id} | no body | no body | 204 | 400; 403; 404; 409; 500 |

### CustomersController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/customers?search= | `query`: `search?` | `List<StoreCustomerDto>` (includes `OrderCount`, `CounterSaleCount`, `TotalSpent`) | 200 | 403 no store |
| GET /api/customers/lookup?q= | `query`: `q?` | `List<StoreCustomerLookupDto>` | 200 | 403 no store |
| GET /api/customers/{id}/history | no body | `List<StoreCustomerHistoryItem>` | 200 | 403; 404 |
| GET /api/customers/{id} | no body | `StoreCustomerDto` | 200 | 403; 404 |
| POST /api/customers | `SaveStoreCustomerRequest` (`FullName`, `DocumentNumber?`, `Email?`, `Phone?`, `Notes?`) | `StoreCustomerDto` | 201 | 400 or 409 `ProblemDetails`; 403 no store |
| PUT /api/customers/{id} | `SaveStoreCustomerRequest` | `StoreCustomerDto` | 200 | 400 or 409 `ProblemDetails`; 403; 404 |
| DELETE /api/customers/{id} | no body | no body | 204 | 403; 404 |

### Dashboard and reports

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/dashboard/stats | no body | `DashboardStatsResponse` (`TotalSkuCount`, `InventoryValue`, alerts and movements) | 200 | 403; 500 |
| GET /api/reports?from&to | `query`: `from?`, `to?` (`DateOnly`) | `StoreReportResponse` (`SalesByDay`, `TopProducts`, `CashShifts`) | 200 | 400 invalid range; 500 |

### StoresController

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/stores | no body | `List<StoreSummaryDto>` (one item) | 200 | 403 no store; 404 store no longer exists |
| GET /api/stores/{id} | no body | `StoreDto` (includes `Cuit`, `LegalName`, `IvaCondition`, `GrossIncomeNumber`, `ActivityStartDate`) | 200 | 404 |
| GET /api/stores/{id}/settings | no body | `StoreSettingsDto` | 200 | 400 or 404 by domain |
| PUT /api/stores/{id}/settings | `UpdateStoreSettingsRequest` (flags and Mercado Pago credentials) | `StoreSettingsDto` | 200 | 400 or 404 by domain |
| GET /api/stores/{id}/settings/mercadopago/oauth/authorize | no body | `MercadoPagoOAuthAuthorizationUrlDto` (`AuthorizationUrl`) | 200 | 403; 429 on ticket issue (with `Retry-After`) |
| GET /api/stores/{id}/settings/mercadopago/oauth/start?ticket= | `query`: `ticket?` | no body, redirect | 302 | — |
| GET /api/stores/settings/mercadopago/oauth/callback | `query`: `state?`, `code?`, `error?`, `error_description?` | no body, redirect with `?oauth=success` or `?oauth=error` | 302 | — |
| GET /api/stores/subdomain/{subdomain} | no body | `StoreDto` | 200 | 404 when it is not your store |
| GET /api/stores/agreement-versions?locale= | `query`: `locale?` | `MerchantAgreementCurrentVersionsDto` (includes `TermsSha256`, `DpaSha256` and `selfSignupOpen`) | 200 | 400 invalid locale |
| POST /api/stores/{id}/agreement-acceptance | `AcceptMerchantAgreementDto` (`AcceptTerms`, `AcceptDpa`, `Locale?`) | `MerchantAgreementAcceptanceStatusDto` | 200 | 400 `MerchantAgreement.AcceptanceClosed` or other validation; 404 |
| POST /api/stores/register | `CreateStoreDto` (`Name`, `Address`, `Subdomain`, `OwnerUsername`, `OwnerPassword`, `Email`, `Cuit`, `AcceptTerms`, `AcceptDpa`, `DataTransferConsentVersion?`; optional `Phone?`, `LegalName?`, `Hours?`, `LogoUrl?`, `FooterMessage?`, `Latitude?`, `Longitude?`, `Locale?`) | `RegisterStoreResponseDto` (`StoreId`, `UserId`) | 201 | 400 `MerchantAgreement.SelfSignupClosed`, `MerchantAgreement.AcceptanceRequired`, `DataTransferConsent.Missing`, `DataTransferConsent.Outdated` or other validation; 409 |
| PUT /api/stores/{id} | `UpdateStoreDto` (optional fields) | `StoreDto` | 200 | 400 or 404 by domain |
| DELETE /api/stores/{id} | no body | no body | 204 | 404 |
| GET /api/stores/{storeId}/version | no body | `{ "stockVersion": <string> }` | 200 | — |
| GET /api/stores/{storeId}/products | no body | `List<ProductDto>` | 200 | 400 or 404 by domain |
| POST /api/stores/{storeId}/products | `SelectProductsRequest` (`ProductIds: List<Guid>`) | `List<ProductDto>` | 200 | 400 or 404 by domain |
| DELETE /api/stores/{storeId}/products/{productId} | no body | no body | 204 | 404 |
| GET /api/stores/{storeId}/inventory | no body | `List<InventoryDto>` | 200 | — |
| GET /api/stores/{storeId}/inventory/{productId} | no body | `InventoryDto` | 200 | 404 |
| PUT /api/stores/{storeId}/inventory/{productId} | `UpdateInventoryDto` (`Stock`, `MinStock`) | `InventoryDto` | 200 | 400 or 404 by domain |
| PUT /api/stores/{storeId}/products/{productId}/price | `UpdateStoreProductPriceRequest` (`Price`) | `StoreProductPriceDto` | 200 | 400 or 404 by domain |
| GET /api/stores/{storeId}/products/{productId}/price-history | no body | `List<PriceHistoryDto>` | 200 | — |

### StorefrontController

`X-Order-Token` is the header for the order token. The controller resolves the subdomain from `query`. A missing or mismatched subdomain returns 400. A missing or inactive store returns 404.

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/storefront/products?subdomain= | `query`: `subdomain`, `search?`, `page`, `pageSize` (24), `categoryId?` | `PaginatedResponse<StorefrontProductDto>` (includes `AvailableStock`, `InStock`, `Images`) | 200 | 400; 404 inactive store |
| GET /api/storefront/products/{id}?subdomain= | no body | `StorefrontProductDto` | 200 | 400; 404 product or store |
| GET /api/storefront/categories?subdomain= | no body | `List<StorefrontCategoryDto>` | 200 | 400; 404 |
| GET /api/storefront/carts/{id}?subdomain= | no body | `PublicCartDto` (`Items: EcommerceCartItemDto`) | 200 | 400; 404 |
| POST /api/storefront/carts | `CreateOrUpdateCartRequest` (`CartId?`, `CustomerEmail?`, `Items: CartLineRequest[]`) | `PublicCartDto` | 201 new, 200 existing | 400; 404 |
| DELETE /api/storefront/carts/{id}?subdomain= | no body | no body | 204 | 400; 404 |
| POST /api/storefront/orders?subdomain= | `CreateOrderRequest` (`CartId`, `CustomerName`, `CustomerEmail`, `CustomerPhone?`, `FulfillmentMethod`, `PaymentMethod`, address, `Notes?`, `DataTransferConsentVersion?`) | `AnonymousOrderResponseDto` (`Id`, `OrderToken`, `Status`, `PaymentStatus`, `Total`, `CreatedAt`) | 201 | 400 (incl. `DataTransferConsent.Missing` / `DataTransferConsent.Outdated`); 401; 404; 409 |
| GET /api/storefront/orders/status | header `X-Order-Token` | `PublicOrderDto` | 200 | 400 missing header; 404 unknown token |
| POST /api/storefront/orders/{orderId}/payment-preference | header `X-Order-Token` | `PaymentPreferenceResponse` | 200 | 400 missing token, foreign token or ID mismatch |
| GET /api/storefront/orders | `query`: `page`, `pageSize` | `PaginatedResponse<EcommerceOrderDto>` | 200 | 403 no store |
| GET /api/storefront/orders/{id} | no body | `EcommerceOrderDto` | 200 | 403; 404 |
| GET /api/storefront/orders/attention-count | no body | `OrderAttentionCountDto` (`Count`) | 200 | 403 no store |
| GET /api/storefront/orders/{id}/attention-history | no body | `List<OrderAttentionHistoryDto>` | 200 | 403; 404 |
| POST /api/storefront/orders/{id}/attention/resolve | `ResolveAttentionRequest` (`ExpectedReason`, `ExpectedRaisedAt?`, `StockRestores?`) | `EcommerceOrderDto` | 200 | 400 invalid reason or domain error; 403; 404; 409 |
| PUT /api/storefront/orders/{id}/status | `UpdateOrderStatusRequest` (`Status`) | `EcommerceOrderDto` | 200 | 400; 403; 404; 409 |

`EcommerceOrderDto` includes `OrderToken`, `PaymentInReview`, shipping fields, `Items: EcommerceOrderItemDto` and, when present, `Payments: OrderPaymentDto`.

### Public and marketplace

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| GET /api/public/stores | no body | `List<StoreSummaryDto>` | 200 | — |
| GET /api/public/stores/{subdomain} | no body | `PublicStoreDto` (public fields only, no fiscal data) | 200 | 404 |
| GET /api/marketplace/search?query&lat&lng&page=1&pageSize=20 | `query`: `query`, `lat?`, `lng?`, `page`, `pageSize` | `PaginatedResponse<SearchResult>` (`Stores: StoreProductResult[]`) | 200 | 400 missing `query` |
| GET /api/marketplace/products/{productId}/stores | no body | `List<StoreProductResult>` (`Stock`, `Price`, `Distance?`) | 200 | — |
| GET /api/config/features | no body | `FeaturesConfigResponse` (`TaxesEnabled`, `WithdrawalRequestsEnabled`, `MarketplaceEnabled`, `StorefrontEnabled`, `DeploymentMode`, `InternationalTransferConsent`) | 200 | — |

### International data transfer consent

`GET /api/config/features` returns `internationalTransferConsent` (`InternationalTransferConsentConfig`):

```json
{
  "enabled": true,
  "provider": "Hostinger International Ltd.",
  "country": "Brasil",
  "textVersion": "2026-12-11",
  "text": "Consiento expresamente que mis datos personales se transfieran a Hostinger International Ltd., que aloja ArggonStores en Brasil, para que el servicio pueda funcionar (Ley 25.326, art. 12). Podés leer más en la Política de privacidad."
}
```

When `Privacy:InternationalTransfer:Enabled` is `true` (`internationalTransferConsent.enabled: true`), clients must display `internationalTransferConsent.text` with an unchecked required consent checkbox and send `dataTransferConsentVersion` equal to `internationalTransferConsent.textVersion` on:

- `POST /api/account/register` (`CustomerRegisterRequest`)
- `POST /api/storefront/orders?subdomain=` (`CreateOrderRequest`)
- `POST /api/stores/register` (`CreateStoreDto`, evaluated after the `MerchantAgreement:Published` self-signup gate and `acceptTerms` / `acceptDpa` checks)

If `dataTransferConsentVersion` is missing/blank or does not match `internationalTransferConsent.textVersion`, all three endpoints reject the request with **400 Bad Request** without persisting the customer, order (the cart is preserved), or store:

| Code | Cause | `detail` / `error` (Spanish) | `detailEn` (English, store sign-up only) |
|---|---|---|---|
| `DataTransferConsent.Missing` | `dataTransferConsentVersion` omitted, `null`, or blank | `Tenés que consentir la transferencia de tus datos personales para continuar. Marcá la casilla; si no la ves, recargá la página.` | `You have to consent to the transfer of your personal data to continue. Tick the box; if you cannot see it, reload the page.` |
| `DataTransferConsent.Outdated` | `dataTransferConsentVersion` differs from `internationalTransferConsent.textVersion` | `El texto del consentimiento para transferir tus datos personales cambió. Recargá la página, leelo de nuevo y volvé a marcar la casilla.` | `The text of the consent to the transfer of your personal data changed. Reload the page, read it again and tick the box again.` |

Payload shape per endpoint:
- `POST /api/stores/register`: RFC 9457 `ProblemDetails` (`status: 400`, `code`, `detail`, `detailEn`).
- `POST /api/storefront/orders?subdomain=`: RFC 9457 `ProblemDetails` (`status: 400`, `code`, `detail`).
- `POST /api/account/register`: `{ "error": "<Spanish message>" }` (`AccountController` maps validation errors to `error` rather than `ProblemDetails`).

When `Privacy:InternationalTransfer:Enabled` is `false` (for example, on self-hosted instances that keep personal data in-country), `GET /api/config/features` returns `internationalTransferConsent.enabled: false` (the remaining fields still carry configured metadata), and the three endpoints ignore `dataTransferConsentVersion` (it may be omitted, `null`, or any string) and record no consent row.

### Mercado Pago webhooks

| Endpoint | Request | Response | Success | Errors |
|---|---|---|---|---|
| POST /api/webhooks/mercadopago | raw JSON parsed to `MercadoPagoWebhookNotification` (`Topic?`, `Action?`, `PaymentId?`, `UserId?`); no public DTO | no body | 200, also for ignored notifications | 400 malformed JSON; 403 invalid, stale signature or different `data.id`; 413 body over 64 KB; 503 store or `WebhookSecret` unresolved |
| GET /api/webhooks/events/failed?take= | `query`: `take` (1..200, default 50) | `List<FailedWebhookEventResponse>` (`Provider`, `ProviderReference`, `RetryCount`, `LastError`, `CreatedAt`, `UpdatedAt`) | 200 | 403 no store |
| POST /api/webhooks/events/{id}/requeue | no body | no body | 200 | 403 no store; 404; 409 when the event is not `Failed` |

`FailedWebhookEventResponse` is a private record in `WebhookEventsAdminController.cs:97`.

## Follow-ups

- Request and response shapes with status codes are in [DTO shapes and status codes](#dto-shapes-and-status-codes). Generating them from OpenAPI/Swagger remains open (issue #902).
- TODO: confirm whether the Postman collection in `postman/` is current.
