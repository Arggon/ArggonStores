# Referencia de la API HTTP de ArggonStores

> Estado: actualizado a `master`. Describe solo lo que hace el código hoy.
> Versión en inglés: [docs/en/api-reference/README.md](../../en/api-reference/README.md).

Esta referencia es un **mapa de endpoints** agrupado por controlador: método, ruta, autenticación, rol, alcance de tienda y límite de solicitudes. Las formas de pedido y respuesta, con sus códigos de estado, están en [Formas de DTO y códigos de estado](#formas-de-dto-y-códigos-de-estado). Si tenés el entorno de desarrollo levantado, Swagger UI está disponible solo en Development (`src/api/ArggonStores.Api/Program.cs`).

## Cómo leer las tablas

- **Auth**
  - `anónimo`: `[AllowAnonymous]`.
  - `staff`: JWT de personal. La política por defecto rechaza tokens de cliente (`Program.cs:369-384`).
  - `Manager`, `Cashier`: roles del JWT de personal.
  - `cliente`: política `Customer` (claim `SubjectType` de cliente, `Program.cs:374`).
- **Tienda**: `[RequireStore]` (`Filters/RequireStoreAttribute.cs:10-38`). Exige que el token tenga la tienda del usuario; si no, devuelve **403**. Si la ruta tiene el parámetro indicado (por defecto `storeId`, o `id` cuando se aclara), tiene que ser tu tienda o devuelve **403**. Se saltea en endpoints anónimos.
- **Límite**: política de `RateLimiting/RateLimiterPolicyExtensions.cs` (ver [Límites](#límites-de-solicitudes)). "—" significa sin política propia.
- Las rutas se muestran completas, tal como las expone la API (empiezan con `/api/`).

## Autenticación del personal — `AuthController` (`src/api/ArggonStores.Api/Controllers/AuthController.cs`)

| Método | Ruta | Auth | Límite | Línea |
|---|---|---|---|---|
| POST | /api/auth/login | anónimo | Login | :34-37 |
| POST | /api/auth/refresh | anónimo | SessionRefresh | :51-54 |
| POST | /api/auth/logout | anónimo | Login | :85-88 |

## Cuenta del cliente — `AccountController` (`src/api/ArggonStores.Api/Controllers/AccountController.cs`)

| Método | Ruta | Auth | Límite | Línea |
|---|---|---|---|---|
| POST | /api/account/register | anónimo | Register | :57-61 |
| POST | /api/account/login | anónimo | Login | :67-71 |
| GET | /api/account/antiforgery/token | anónimo | Antiforgery | :82-85 |
| POST | /api/account/refresh | anónimo | SessionRefresh | :110-114 |
| POST | /api/account/logout | cliente | Login | :138-142 |
| GET | /api/account/me | cliente | AuthenticatedApi | :130 |
| GET | /api/account/me/export | cliente | AuthenticatedApi | :142 |
| DELETE | /api/account/me | cliente | AuthenticatedApi | :161 |
| PUT | /api/account/profile | cliente | AuthenticatedApi | :178 |
| POST | /api/account/change-password | cliente | AuthenticatedApi | :192-196 |
| GET | /api/account/addresses | cliente | AuthenticatedApi | :211-214 |
| POST | /api/account/addresses | cliente | AuthenticatedApi | :223-227 |
| PUT | /api/account/addresses/{id} | cliente | AuthenticatedApi | :236-240 |
| DELETE | /api/account/addresses/{id} | cliente | AuthenticatedApi | :249-253 |
| PUT | /api/account/addresses/{id}/default | cliente | AuthenticatedApi | :262-266 |
| GET | /api/account/orders?page=1&pageSize=20 | cliente | AuthenticatedApi | :277-280 |
| GET | /api/account/orders/{orderId} | cliente | AuthenticatedApi | :294-297 |
| POST | /api/account/orders/{orderId}/payment-preference | cliente | AuthenticatedApi | :313-317 |

## Caja — `CashController` (`src/api/ArggonStores.Api/Controllers/CashController.cs`, staff a nivel de clase, :14)

| Método | Ruta | Rol | Línea |
|---|---|---|---|
| POST | /api/cash/start-shift | Cashier, Manager | :50-52 |
| POST | /api/cash/end-shift | Cashier, Manager | :69-71 |
| POST | /api/cash/pay-in | Cashier, Manager | :91-93 |
| POST | /api/cash/pay-out | Cashier, Manager | :113-115 |
| GET | /api/cash/current-shift | Cashier, Manager (200 con turno o 204 sin turno) | :138-142 |
| GET | /api/cash/shifts | Manager | :150-152 |
| GET | /api/cash/shifts/pending-reconciliation | Manager | :161-163 |
| POST | /api/cash/shifts/{id}/approve | Manager | :172-174 |
| POST | /api/cash/shifts/{id}/adjust | Manager | :197-199 |
| GET | /api/cash/shifts/{id}/report | Cashier, Manager | :222-224 |

Sin `[RequireStore]` ni límite propio. TODO: confirmar dónde se aplica el alcance de tienda (servicio de caja).

## Ventas del POS — `SalesController` (`src/api/ArggonStores.Api/Controllers/SalesController.cs`, staff + `[RequireStore]`, :21-22)

| Método | Ruta | Rol | Límite | Línea |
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

## Productos — `ProductsController` (`src/api/ArggonStores.Api/Controllers/ProductsController.cs`, staff + `[RequireStore]`, :15-16)

| Método | Ruta | Rol | Línea |
|---|---|---|---|
| GET | /api/products | staff | :36 |
| GET | /api/products/barcode/{barcode} | staff | :51 |
| GET | /api/products/{id} | staff | :64 |
| POST | /api/products | Manager | :77-78 |
| PUT | /api/products/{id} | Manager | :96-97 |
| DELETE | /api/products/{id} | Manager | :124-125 |
| GET | /api/products/top-selling | staff (403 sin tienda) | :146-150 |
| GET | /api/products/catalog?page&pageSize | staff | :156-163 |

`catalog` es el catálogo global de la plataforma (no filtra por tienda, `:160`).

## Categorías — `CategoriesController` (`src/api/ArggonStores.Api/Controllers/CategoriesController.cs`, staff, :12)

| Método | Ruta | Rol | Línea |
|---|---|---|---|
| GET | /api/categories | staff | :27-28 |
| POST | /api/categories | Manager | :37-39 |
| GET | /api/categories/{id} | staff | :66-67 |
| PUT | /api/categories/{id} | Manager | :79-81 |
| DELETE | /api/categories/{id} | Manager | :111-113 |

Sin `[RequireStore]`. TODO: confirmar si las categorías son globales o por tienda (`CategoryService`).

## Clientes de la tienda — `CustomersController` (`src/api/ArggonStores.Api/Controllers/CustomersController.cs`, staff + `[RequireStore]`, :13-14)

| Método | Ruta | Rol | Línea |
|---|---|---|---|
| GET | /api/customers?search= | Manager | :26-28 |
| GET | /api/customers/lookup?q= | Manager, Cashier | :35-37 |
| GET | /api/customers/{id}/history | Manager | :44-46 |
| GET | /api/customers/{id} | Manager | :53-55 |
| POST | /api/customers | Manager | :62-64 |
| PUT | /api/customers/{id} | Manager | :78-80 |
| DELETE | /api/customers/{id} | Manager | :94-96 |

## Panel y reportes

| Método | Ruta | Auth | Archivo:línea |
|---|---|---|---|
| GET | /api/dashboard/stats | Manager + `[RequireStore]` | DashboardController.cs:11-25 |
| GET | /api/reports?from&to (DateOnly) | Manager + `[RequireStore]` | ReportsController.cs:13-28 |

## Tiendas — `StoresController` (`src/api/ArggonStores.Api/Controllers/StoresController.cs`, staff + `[RequireStore]`, :24-25)

| Método | Ruta | Rol / alcance | Límite | Línea |
|---|---|---|---|---|
| GET | /api/stores | Manager; devuelve solo tu propia tienda (lista de un elemento). 403 si tu token no tiene tienda, 404 si tu tienda ya no existe | — | :63-69 |
| GET | /api/stores/{id} | staff, `id` = tu tienda | — | :71-73 |
| GET | /api/stores/{id}/settings | staff, `id` = tu tienda | — | :82-84 |
| PUT | /api/stores/{id}/settings | Manager, `id` = tu tienda | — | :95-98 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/authorize | Manager, `id` = tu tienda | AuthenticatedApi | :128-132 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/start?ticket= | anónimo (usa ticket) | PublicRead | :165-168 |
| GET | /api/stores/settings/mercadopago/oauth/callback | anónimo | PublicRead | :196-199 |
| GET | /api/stores/subdomain/{subdomain} | staff; subdomain must resolve to **your** store (404 when missing/inactive/not-yours — no existence oracle; full StoreDto incl. fiscal). Public fields: GET /api/public/stores/{subdomain} | AuthenticatedApi | :404 |
| GET | /api/stores/agreement-versions?locale= | anónimo; versiones vigentes del Acuerdo y del DPA más `selfSignupOpen` (bool, `MerchantAgreement:Published`) | PublicRead | :271 |
| GET | /api/stores/{id}/agreement-acceptance | Manager, `id` = tu tienda; estado de aceptación vigente del comercio | AuthenticatedApi | :289 |
| GET | /api/stores/{id}/agreement-acceptance/terms | Manager, `id` = tu tienda; texto y versión aceptados | AuthenticatedApi | :298 |
| POST | /api/stores/{id}/agreement-acceptance | Manager, `id` = tu tienda. **Cerrado mientras `MerchantAgreement:Published` esté apagado** (por defecto): 400 `MerchantAgreement.AcceptanceClosed`, no registra nada | AuthenticatedApi | :312 |
| POST | /api/stores/register | anónimo (alta de tienda). **Cerrado mientras `MerchantAgreement:Published` esté apagado** (por defecto): 400 `MerchantAgreement.SelfSignupClosed`, no escribe nada. Ver `docs/runbooks/merchant-agreement-published-gate.md` | Register | :443-446 |
| PUT | /api/stores/{id} | Manager, `id` = tu tienda | — | :294-297 |
| DELETE | /api/stores/{id} | Manager, `id` = tu tienda | — | :309-312 |
| GET | /api/stores/{storeId}/version | staff, tu tienda | — | :321-322 |
| GET | /api/stores/{storeId}/products | staff, tu tienda | — | :328-329 |
| POST | /api/stores/{storeId}/products | Manager, tu tienda | — | :341-343 |
| DELETE | /api/stores/{storeId}/products/{productId} | Manager, tu tienda | — | :355-357 |
| GET | /api/stores/{storeId}/inventory | staff, tu tienda | — | :366-367 |
| GET | /api/stores/{storeId}/inventory/{productId} | staff, tu tienda | — | :373-374 |
| PUT | /api/stores/{storeId}/inventory/{productId} | Manager, tu tienda | — | :383-385 |
| PUT | /api/stores/{storeId}/products/{productId}/price | Manager, tu tienda | — | :397-399 |
| GET | /api/stores/{storeId}/products/{productId}/price-history | Manager, tu tienda | — | :421-423 |

## Tienda online — `StorefrontController` (`src/api/ArggonStores.Api/Controllers/StorefrontController.cs`)

| Método | Ruta | Auth | Límite | Línea |
|---|---|---|---|---|
| GET | /api/storefront/products?subdomain= | anónimo (con caché) | PublicRead | :65-71 |
| GET | /api/storefront/products/{id}?subdomain= | anónimo | PublicRead | :89-92 |
| GET | /api/storefront/categories?subdomain= | anónimo (con caché) | PublicRead | :104-110 |
| GET | /api/storefront/carts/{id}?subdomain= | anónimo | PublicRead | :122-125 |
| POST | /api/storefront/carts | anónimo | Cart | :153-160 |
| DELETE | /api/storefront/carts/{id}?subdomain= | anónimo | Cart | :201-204 |
| POST | /api/storefront/orders?subdomain= | anónimo | Order | :288-291 |
| GET | /api/storefront/orders/status | anónimo (token del pedido) | PublicRead | :378-381 |
| POST | /api/storefront/orders/{orderId}/payment-preference | anónimo (token del pedido) | StorefrontPaymentPreference | :409-412 |
| GET | /api/storefront/orders | Manager, Cashier | — | :465-467 |
| GET | /api/storefront/orders/{id} | Manager, Cashier | — | :367-369 |
| GET | /api/storefront/orders/attention-count | Manager, Cashier | — | :489-491 |
| GET | /api/storefront/orders/{id}/attention-history | Manager, Cashier | — | :506-508 |
| POST | /api/storefront/orders/{id}/attention/resolve | Manager | — | :519-521 |
| PUT | /api/storefront/orders/{id}/status | Manager, Cashier | — | :560-562 |

Sin `[RequireStore]` en el controlador. La tienda se resuelve desde `subdomain` y el token de pedido viaja en `X-Order-Token` (ver [Formas de DTO y códigos de estado](#formas-de-dto-y-códigos-de-estado)). TODO: confirmar el alcance de `SubdomainMiddleware` cuando el token ya trae una tienda.

## Público, imágenes, marketplace y federación

| Método | Ruta | Auth | Límite | Controlador |
|---|---|---|---|---|
| GET | /api/public/stores | anónimo (con caché) | PublicRead | `PublicController` |
| GET | /api/public/stores/{subdomain} | anónimo (con caché) | PublicRead | `PublicController` |
| GET | /api/product-images/{imageId} | anónimo (inmutable, caché agresiva) | — | `ProductImagesController` |
| GET | /api/marketplace/search?query&lat&lng&page=1&pageSize=20 | anónimo (`[RequireMarketplaceEnabled]`); 400 si falta `query` | PublicRead | `MarketplaceController` |
| GET | /api/marketplace/products/{productId}/stores | staff (`[RequireMarketplaceEnabled]`) | — | `MarketplaceController` |
| GET | /api/config/features | anónimo | — | `FeaturesConfigController` |
| POST | /api/federation/register | anónimo (`[RequireMarketplaceEnabled]`); registra instancia self-hosted | Register | `FederationController` |
| PUT | /api/federation/stores/{instanceId}/catalog | anónimo + header `X-Federation-Key` (`[RequireMarketplaceEnabled]`) | Webhook | `FederationController` |
| GET | /api/federation/catalog/master?page=1&pageSize=100 | anónimo (`[RequireMarketplaceEnabled]`) | PublicRead | `FederationController` |
| GET | /api/federation/status | Manager + `[RequireStore]` | — | `FederationController` |
| POST | /api/federation/sync | Manager + `[RequireStore]` | — | `FederationController` |

## Botón de arrepentimiento — `WithdrawalController` (`src/api/ArggonStores.Api/Controllers/WithdrawalController.cs`)

Todos los endpoints responden **404** si `Storefront:WithdrawalRequestsEnabled` está desactivado.

| Método | Ruta | Auth | Límite |
|---|---|---|---|
| POST | /api/storefront/withdrawal-requests | anónimo (requiere pedido válido) | PublicRead |
| GET | /api/storefront/withdrawal-requests/{orderId} | anónimo | PublicRead |
| GET | /api/storefront/withdrawal-requests/merchant | Manager, Cashier | — |
| POST | /api/storefront/withdrawal-requests/merchant/{id}/accept | Manager, Cashier | — |
| POST | /api/storefront/withdrawal-requests/merchant/{id}/reject | Manager, Cashier | — |
| POST | /api/storefront/withdrawal-requests/merchant/{id}/refunded | Manager, Cashier | — |

## Exportación de datos del comercio — `MerchantDataExportController`

| Método | Ruta | Auth | Límite |
|---|---|---|---|
| GET | /api/export/merchant | Manager + `[RequireStore]` | DataExport |

## Administración de plataforma — `PlatformAdminController` (`src/api/ArggonStores.Api/Controllers/PlatformAdminController.cs`)

Requiere políticas `PlatformAdmin` (Microsoft Entra grupo asignado) y `RequireRecentStepUp` (ver [`docs/runbooks/platformadmin-entra.md`](../../runbooks/platformadmin-entra.md)).

| Método | Ruta | Uso |
|---|---|---|
| GET | /api/platform-admin/ping | Health/auth check de PlatformAdmin |
| POST | /api/platform-admin/step-up-check | Verifica step-up reciente |
| PUT | /api/platform-admin/products/{id} | Edita producto del catálogo maestro de plataforma |
| POST | /api/platform-admin/stores/{storeId}/operational-purge-authorizations | Autoriza depuración operativa de una tienda |
| GET | /api/platform-admin/billing/invoice-hooks/needs-receptor | Lista hooks de factura estacionados (`Billing:PlatformInvoiceOpsEnabled`) |
| POST | /api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date | Reencola hook con fecha (`Billing:PlatformInvoiceOpsEnabled`) |
| POST | /api/platform-admin/billing/invoice-hooks/{hookId}/close-not-invoiceable | Cierra hook como no facturable (`Billing:PlatformInvoiceOpsEnabled`) |

## Facturación y suscripciones (desactivado para comercios — ADR-0017)

`Billing:SubscriptionsEnabled` es **`false`** por defecto en el modelo Open Source gratuito para comercios. Estos controladores permanecen en el código para reutilización B2B (distribuidores y marcas):

| Método | Ruta | Auth | Controlador |
|---|---|---|---|
| GET | /api/public/billing/plans | anónimo (`PublicRead`); devuelve `SubscriptionsEnabled = false` | `PublicBillingController` |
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

## Webhooks de Mercado Pago

| Método | Ruta | Auth | Límite | Controlador |
|---|---|---|---|---|
| POST | /api/webhooks/mercadopago | anónimo, validado por firma; cuerpo máx. 64 KB (413) | Webhook | `MercadoPagoWebhookController` |
| POST | /api/webhooks/mercadopago/subscription | anónimo, validado por firma (suscripciones plataforma) | Webhook | `PlatformMercadoPagoSubscriptionWebhookController` |
| GET | /api/webhooks/events/failed?take= | Manager + `[RequireStore]` | — | `WebhookEventsAdminController` |
| POST | /api/webhooks/events/{id}/requeue | Manager + `[RequireStore]` | — | `WebhookEventsAdminController` |

## Errores

- **Errores de dominio** (`Extensions/ErrorHttpMapper.cs:9-63`): Conflict → **409** con texto; NotFound → **404** sin cuerpo; Validation → **400**. Una validación con código devuelve ProblemDetails (RFC 9457) con la extensión `code` y metadatos extra. Si no tiene código, devuelve el texto plano (compatibilidad). Cualquier otro error → **500** con texto.
- **Excepción no controlada** (`Program.cs:560-583`): **500** con `{ "error": "Internal Server Error", "statusCode": 500, "traceId": "..." }`.
- **401/403**: sin token o rol → 401/403 de ASP.NET; `[RequireStore]` → 403.

## Límites de solicitudes

Todos por IP salvo StorefrontPaymentPreference. Los valores por defecto se pueden cambiar por configuración (`RateLimiterPolicyExtensions.cs:166-173`). Al superarlos, la respuesta es **429** con header `Retry-After` y cuerpo `{ "error": "Demasiados intentos. Intentá nuevamente en N segundos|minutos", "retryAfter": N }` (:117-151).

| Política | Por defecto | Línea |
|---|---|---|
| Login | 5 cada 15 min (ventana fija) | :40-41 |
| SessionRefresh | 60 cada 60 s (deslizante) | :53-54 |
| Register | 10 cada 15 min (fija) | :56-57 |
| PaymentPreference | 30 cada 15 min (fija) | :59-60 |
| Cart | 60 cada 15 min (fija) | :62-63 |
| Order | 10 cada 60 s (deslizante) | :67-68 |
| StorefrontPaymentPreference | por token de pedido 10/60 s y por IP 30/15 min (encadenado) | :75-80, :288-296 |
| Antiforgery | 60 cada 60 s (deslizante) | :91-92 |
| PublicRead | 100 cada 60 s (deslizante) | :98-99 |
| AuthenticatedApi | 100 cada 15 min (fija) | :103-104 |
| Webhook | 100 cada 60 s (deslizante) | :114-115 |

## Formas de DTO y códigos de estado

Esta sección complementa el mapa de endpoints. `Pedido` es el tipo del cuerpo JSON. "Sin cuerpo" indica que el endpoint no lee un body. Los parámetros de query se resumen como `query`. `Respuesta` es el tipo del cuerpo cuando el endpoint devuelve JSON. `Éxito` y `Errores` son los códigos que devuelve el controlador. Los 401, 403 y 429 generales no se repiten en cada fila. Mirá [Errores](#errores) y [Límites de solicitudes](#límites-de-solicitudes). El cuerpo de los errores de dominio sigue el mapeo de [Errores](#errores).

`PaginatedResponse<T>` (`src/shared/ArggonStores.Shared/Products/Product.cs:56`) trae `Items`, `Page`, `PageSize`, `TotalCount` y `TotalPages`. Los tipos viven en `src/shared/ArggonStores.Shared`, salvo `ShiftQueryParameters` y `SelectProductsRequest` (`src/api/ArggonStores.Application/Stores/`) y `FeaturesConfigResponse` (`FeaturesConfigController.cs:30`).

### AuthController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| POST /api/auth/login | `LoginRequest` (`Username`, `Password`) | `LoginResponse` (`AccessToken`, `RefreshToken`, `User: UserDto`) | 200 | 401; 403 `ProblemDetails` con `code` de `StoreAccessDeniedException` |
| POST /api/auth/refresh | `RefreshRequest` (`RefreshToken`) | `RefreshResponse` (mismos campos que `LoginResponse`) | 200 | 401 refresh inválido, usuario inactivo o tienda inactiva; 403 para Cashier sin acceso |
| POST /api/auth/logout | `LogoutRequest` (`RefreshToken`) | sin cuerpo | 200 | — |

### AccountController

Los endpoints con `[ValidateCustomerAntiforgery]` devuelven 400 con `{ "error": "Missing or invalid antiforgery token." }` cuando falta el token. Aplica a `register`, `login`, `refresh`, `logout`, `profile`, `change-password` y las mutaciones de `addresses`.

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| POST /api/account/register | `CustomerRegisterRequest` (`Email`, `Password`, `FullName`, `Phone?`, `DataTransferConsentVersion?`) | `CustomerAuthResponse` (`AccessToken`, `Customer: CustomerDto`) | 200 | 400 validación (incluye `dataTransferConsentVersion` faltante o desactualizada, devuelta como `{ "error": "..." }`); 409 conflicto |
| POST /api/account/login | `CustomerLoginRequest` (`Email`, `Password`) | `CustomerAuthResponse` | 200 | 401 credenciales inválidas |
| GET /api/account/antiforgery/token | sin cuerpo | `AntiforgeryTokenResponse` (`Token`, `HeaderName`) | 200 | — |
| POST /api/account/refresh | sin cuerpo o `CustomerRefreshRequest` (`RefreshToken?`); también lee la cookie | `CustomerRefreshResponse` (`AccessToken`, `Customer`) | 200 | 401 refresh inválido, con `{ "error": "Invalid refresh token" }` |
| POST /api/account/logout | sin cuerpo | sin cuerpo | 200 | — |
| GET /api/account/me | sin cuerpo | `CustomerDto` | 200 | 401 `{ "error": "Invalid customer session." }` |
| PUT /api/account/profile | `CustomerProfileUpdateRequest` (`FullName`, `Phone?`) | `CustomerDto` | 200 | 401 sesión inválida; 400 validación |
| POST /api/account/change-password | `CustomerChangePasswordRequest` (`CurrentPassword`, `NewPassword`) | `CustomerMessageResponse` (`Message`) | 200 | 401 sesión inválida; 400 contraseña actual incorrecta |
| GET /api/account/addresses | sin cuerpo | `IReadOnlyList<CustomerAddressDto>` | 200 | 401 sesión inválida |
| POST /api/account/addresses | `CustomerAddressRequest` (`Label`, `Line1`, `Line2?`, `City`, `StateOrProvince`, `PostalCode?`, `IsDefault`) | `CustomerAddressDto` | 201 | 401; 400 validación o límite de direcciones |
| PUT /api/account/addresses/{id} | `CustomerAddressRequest` | `CustomerAddressDto` | 200 | 401; 400; 404 |
| DELETE /api/account/addresses/{id} | sin cuerpo | `CustomerMessageResponse` (`Message = "OK"`) | 200 | 401; 404 |
| PUT /api/account/addresses/{id}/default | sin cuerpo | `CustomerMessageResponse` (`Message = "OK"`) | 200 | 401; 404 |
| GET /api/account/orders?page=1&pageSize=20 | sin cuerpo | `PaginatedResponse<CustomerOrderDto>` | 200 | 401 sesión inválida |
| GET /api/account/orders/{orderId} | sin cuerpo | `CustomerOrderDetailDto` (incluye `Items: EcommerceOrderItemDto` y `PaymentInReview`) | 200 | 401; 404 |
| POST /api/account/orders/{orderId}/payment-preference | sin cuerpo | `PaymentPreferenceResponse` | 200 | 401; 404; 400 si el pedido ya no se puede pagar |

### CashController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| POST /api/cash/start-shift | `StartShiftRequest` (`OpeningBalance`, `Notes?`) | `CashShiftResponse` | 201 | 400 "Store not found" o dominio de caja |
| POST /api/cash/end-shift | `EndShiftRequest` (`ClosingBalance`, `Notes?`) | `CashShiftResponse` | 200 | 400 dominio de caja |
| POST /api/cash/pay-in | `PayInRequest` (`Amount`, `Notes?`) | `CashTransactionResponse` | 201 | 400 "Store not found" o dominio de caja |
| POST /api/cash/pay-out | `PayOutRequest` (`Amount`, `Notes?`) | `CashTransactionResponse` | 201 | 400 "Store not found" o dominio de caja |
| GET /api/cash/current-shift | sin cuerpo | `CashShiftResponse` | 200 con turno, 204 sin turno | 400 "Store not found" |
| GET /api/cash/shifts | `query`: `ShiftQueryParameters` (`Page`, `PageSize`, `CashierId?`, `From?`, `To?`) | `PaginatedResponse<CashShiftSummary>` | 200 | 400 "Store not found" |
| GET /api/cash/shifts/pending-reconciliation | `query`: `ShiftQueryParameters` | `PaginatedResponse<CashShiftSummary>` | 200 | 400 "Store not found" |
| POST /api/cash/shifts/{id}/approve | sin cuerpo | `CashShiftSummary` | 200 | 400 "Store not found"; 401 sin usuario |
| POST /api/cash/shifts/{id}/adjust | `AdjustShiftRequest` (`NewClosingBalance`, `Note?`) | `CashShiftSummary` | 200 | 400 "Store not found"; 401 sin usuario |
| GET /api/cash/shifts/{id}/report | sin cuerpo | `CashShiftReport` (`Shift`, `Summary`, `Transactions`) | 200 | 400; 401 sin usuario; 403 otro cajero; 404 sin turno |

### SalesController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| POST /api/sales | `CreateSaleRequest` (`ExternalId`, `Items: SaleItemRequest[]`, `CashTendered`, `PaymentMethod`, `CustomerId?`) | `SaleResponse` | 201 nueva, 200 si `ExternalId` ya existe | 400 sin tienda, sin cajero o validación; 403; 409 conflicto de número de recibo |
| GET /api/sales | `query`: `search?`, `page`, `pageSize`, `fromDate?`, `toDate?` | `PaginatedResponse<SaleResponse>` | 200 | 403 sin tienda |
| GET /api/sales/stats | sin cuerpo | `SalesStatsResponse` | 200 | 403 sin tienda |
| GET /api/sales/{id} | sin cuerpo | `SaleResponse` | 200 | 403; 404 |
| GET /api/sales/{id}/receipt (PDF) | sin cuerpo | `application/pdf` (`recibo-{ReceiptNumber}.pdf`) | 200 | 403; 404 |
| POST /api/sales/receipt-preview (PDF) | `CreateSaleRequest` | `application/pdf` (`recibo-preview.pdf`) | 200 | 400; 401 sin cajero; 403 |
| GET /api/sales/by-external-id/{externalId} | sin cuerpo | `SaleResponse` | 200 | 403; 404 |
| POST /api/sales/{id}/void | sin cuerpo | `SaleResponse` | 200 | 400; 401; 403; 404 |
| POST /api/sales/card-payment | `CardPaymentRequest` (`Token`, `PaymentMethodId`, `Installments`, `IssuerId?`, `PayerEmail?`, `Amount`, `ExternalId`, `Items`, `CustomerId?`) | `CardPaymentResponse` (`Success`, `Sale?`, `PaymentId?`, `StatusDetail?`, `ErrorMessage?`) | 200 | 400; 401; 403; 409; 422 `ProblemDetails` con `paymentId` y `statusDetail`; 503 Mercado Pago no disponible |
| POST /api/sales/payment-preference | `PaymentPreferenceRequest` (`Amount`, `ExternalReference?`) | `PaymentPreferenceResponse` (`InitPoint`, `PreferenceId`, `PublicKey`) | 200 | 400; 401; 403; 503 |
| GET /api/sales/mercadopago-config | sin cuerpo | `MercadoPagoConfig` (`Enabled`, `PublicKey`) | 200 | 403 sin tienda |

`SaleResponse` incluye `ReceiptNumber`, `CashTendered`, `ChangeGiven`, `CashierName`, `Status`, `Source?` y `PaymentMethod` (por defecto `Cash`). `PaymentMethod` en `CardPaymentRequest` es el ID del método de Mercado Pago, no el de la venta.

### ProductsController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/products | `query`: `search?`, `page`, `pageSize`, `categoryId?`, `includeInactive` | `PaginatedResponse<ProductDto>` | 200 | 403 sin tienda |
| GET /api/products/barcode/{barcode} | sin cuerpo | `ProductDto` | 200 | 403; 404 |
| GET /api/products/{id} | sin cuerpo | `ProductDetailDto` | 200 | 403; 404 |
| POST /api/products | `CreateProductRequest` (`Barcode`, `Name`, `Price`, `UnitType`, `TaxRate`, `CategoryId`, `Perishable`, `Images?`) | `ProductDetailDto` | 201 | 400; 403 |
| PUT /api/products/{id} | `UpdateProductRequest` (mismos campos que `CreateProductRequest`) | `ProductDetailDto` | 200 | 400; 403; 404 |
| DELETE /api/products/{id} | sin cuerpo | sin cuerpo | 204 | 403; 404 |
| GET /api/products/top-selling | sin cuerpo | `List<ProductDto>` (9 productos) | 200 | 403 sin tienda |
| GET /api/products/catalog?page&pageSize | `query`: `page`, `pageSize` | `PaginatedResponse<ProductCatalogDto>` | 200 | — |

`Images` usa `ProductImageInputDto` (`Id?`, `ContentType?`, `DataBase64?`): la imagen viaja en base64 dentro del JSON, no como `multipart/form-data`.

### CategoriesController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/categories | sin cuerpo | `List<CategoryListDto>` (`ParentName?`, `ProductCount`) | 200 | — |
| POST /api/categories | `CreateCategoryRequest` (`Name`, `ParentCategoryId?`) | `CategoryListDto` | 201 | 400; 403 sin tienda; 409 nombre duplicado; 500 |
| GET /api/categories/{id} | sin cuerpo | `CategoryListDto` | 200 | 404 |
| PUT /api/categories/{id} | `UpdateCategoryRequest` (`Name`, `ParentCategoryId?`) | `CategoryListDto` | 200 | 400; 403; 404; 409; 500 |
| DELETE /api/categories/{id} | sin cuerpo | sin cuerpo | 204 | 400; 403; 404; 409; 500 |

### CustomersController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/customers?search= | `query`: `search?` | `List<StoreCustomerDto>` (incluye `OrderCount`, `CounterSaleCount`, `TotalSpent`) | 200 | 403 sin tienda |
| GET /api/customers/lookup?q= | `query`: `q?` | `List<StoreCustomerLookupDto>` | 200 | 403 sin tienda |
| GET /api/customers/{id}/history | sin cuerpo | `List<StoreCustomerHistoryItem>` | 200 | 403; 404 |
| GET /api/customers/{id} | sin cuerpo | `StoreCustomerDto` | 200 | 403; 404 |
| POST /api/customers | `SaveStoreCustomerRequest` (`FullName`, `DocumentNumber?`, `Email?`, `Phone?`, `Notes?`) | `StoreCustomerDto` | 201 | 400 o 409 `ProblemDetails`; 403 sin tienda |
| PUT /api/customers/{id} | `SaveStoreCustomerRequest` | `StoreCustomerDto` | 200 | 400 o 409 `ProblemDetails`; 403; 404 |
| DELETE /api/customers/{id} | sin cuerpo | sin cuerpo | 204 | 403; 404 |

### Panel y reportes

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/dashboard/stats | sin cuerpo | `DashboardStatsResponse` (`TotalSkuCount`, `InventoryValue`, alertas y movimientos) | 200 | 403; 500 |
| GET /api/reports?from&to | `query`: `from?`, `to?` (`DateOnly`) | `StoreReportResponse` (`SalesByDay`, `TopProducts`, `CashShifts`) | 200 | 400 rango inválido; 500 |

### StoresController

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/stores | sin cuerpo | `List<StoreSummaryDto>` (un elemento) | 200 | 403 sin tienda; 404 tienda inexistente |
| GET /api/stores/{id} | sin cuerpo | `StoreDto` (incluye `Cuit`, `LegalName`, `IvaCondition`, `GrossIncomeNumber`, `ActivityStartDate`) | 200 | 404 |
| GET /api/stores/{id}/settings | sin cuerpo | `StoreSettingsDto` | 200 | 400 o 404 según dominio |
| PUT /api/stores/{id}/settings | `UpdateStoreSettingsRequest` (flags y credenciales de Mercado Pago) | `StoreSettingsDto` | 200 | 400 o 404 según dominio |
| GET /api/stores/{id}/settings/mercadopago/oauth/authorize | sin cuerpo | `MercadoPagoOAuthAuthorizationUrlDto` (`AuthorizationUrl`) | 200 | 403; 429 al emitir ticket (con `Retry-After`) |
| GET /api/stores/{id}/settings/mercadopago/oauth/start?ticket= | `query`: `ticket?` | sin cuerpo, redirección | 302 | — |
| GET /api/stores/settings/mercadopago/oauth/callback | `query`: `state?`, `code?`, `error?`, `error_description?` | sin cuerpo, redirección con `?oauth=success` o `?oauth=error` | 302 | — |
| GET /api/stores/subdomain/{subdomain} | sin cuerpo | `StoreDto` | 200 | 404 si no es tu tienda |
| GET /api/stores/agreement-versions?locale= | `query`: `locale?` | `MerchantAgreementCurrentVersionsDto` (incluye `TermsSha256`, `DpaSha256` y `selfSignupOpen`) | 200 | 400 locale inválido |
| POST /api/stores/{id}/agreement-acceptance | `AcceptMerchantAgreementDto` (`AcceptTerms`, `AcceptDpa`, `Locale?`) | `MerchantAgreementAcceptanceStatusDto` | 200 | 400 `MerchantAgreement.AcceptanceClosed` u otra validación; 404 |
| POST /api/stores/register | `CreateStoreDto` (`Name`, `Address`, `Subdomain`, `OwnerUsername`, `OwnerPassword`, `Email`, `Cuit`, `AcceptTerms`, `AcceptDpa`, `DataTransferConsentVersion?`; opcionales `Phone?`, `LegalName?`, `Hours?`, `LogoUrl?`, `FooterMessage?`, `Latitude?`, `Longitude?`, `Locale?`) | `RegisterStoreResponseDto` (`StoreId`, `UserId`) | 201 | 400 `MerchantAgreement.SelfSignupClosed`, `MerchantAgreement.AcceptanceRequired`, `DataTransferConsent.Missing`, `DataTransferConsent.Outdated` u otra validación; 409 |
| PUT /api/stores/{id} | `UpdateStoreDto` (campos opcionales) | `StoreDto` | 200 | 400 o 404 según dominio |
| DELETE /api/stores/{id} | sin cuerpo | sin cuerpo | 204 | 404 |
| GET /api/stores/{storeId}/version | sin cuerpo | `{ "stockVersion": <string> }` | 200 | — |
| GET /api/stores/{storeId}/products | sin cuerpo | `List<ProductDto>` | 200 | 400 o 404 según dominio |
| POST /api/stores/{storeId}/products | `SelectProductsRequest` (`ProductIds: List<Guid>`) | `List<ProductDto>` | 200 | 400 o 404 según dominio |
| DELETE /api/stores/{storeId}/products/{productId} | sin cuerpo | sin cuerpo | 204 | 404 |
| GET /api/stores/{storeId}/inventory | sin cuerpo | `List<InventoryDto>` | 200 | — |
| GET /api/stores/{storeId}/inventory/{productId} | sin cuerpo | `InventoryDto` | 200 | 404 |
| PUT /api/stores/{storeId}/inventory/{productId} | `UpdateInventoryDto` (`Stock`, `MinStock`) | `InventoryDto` | 200 | 400 o 404 según dominio |
| PUT /api/stores/{storeId}/products/{productId}/price | `UpdateStoreProductPriceRequest` (`Price`) | `StoreProductPriceDto` | 200 | 400 o 404 según dominio |
| GET /api/stores/{storeId}/products/{productId}/price-history | sin cuerpo | `List<PriceHistoryDto>` | 200 | — |

### StorefrontController

`X-Order-Token` es el header del token de pedido. El subdominio se resuelve con `query` en el controlador. Cuando falta o no coincide con el tenant, devuelve 400. Cuando la tienda no existe o está inactiva, devuelve 404.

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/storefront/products?subdomain= | `query`: `subdomain`, `search?`, `page`, `pageSize` (24), `categoryId?` | `PaginatedResponse<StorefrontProductDto>` (incluye `AvailableStock`, `InStock`, `Images`) | 200 | 400; 404 tienda no activa |
| GET /api/storefront/products/{id}?subdomain= | sin cuerpo | `StorefrontProductDto` | 200 | 400; 404 producto o tienda |
| GET /api/storefront/categories?subdomain= | sin cuerpo | `List<StorefrontCategoryDto>` | 200 | 400; 404 |
| GET /api/storefront/carts/{id}?subdomain= | sin cuerpo | `PublicCartDto` (`Items: EcommerceCartItemDto`) | 200 | 400; 404 |
| POST /api/storefront/carts | `CreateOrUpdateCartRequest` (`CartId?`, `CustomerEmail?`, `Items: CartLineRequest[]`) | `PublicCartDto` | 201 nueva, 200 existente | 400; 404 |
| DELETE /api/storefront/carts/{id}?subdomain= | sin cuerpo | sin cuerpo | 204 | 400; 404 |
| POST /api/storefront/orders?subdomain= | `CreateOrderRequest` (`CartId`, `CustomerName`, `CustomerEmail`, `CustomerPhone?`, `FulfillmentMethod`, `PaymentMethod`, dirección, `Notes?`, `DataTransferConsentVersion?`) | `AnonymousOrderResponseDto` (`Id`, `OrderToken`, `Status`, `PaymentStatus`, `Total`, `CreatedAt`) | 201 | 400 (incluye `DataTransferConsent.Missing` / `DataTransferConsent.Outdated`); 401; 404; 409 |
| GET /api/storefront/orders/status | header `X-Order-Token` | `PublicOrderDto` | 200 | 400 header ausente; 404 token desconocido |
| POST /api/storefront/orders/{orderId}/payment-preference | header `X-Order-Token` | `PaymentPreferenceResponse` | 200 | 400 token ausente, token ajeno o ID distinto |
| GET /api/storefront/orders | `query`: `page`, `pageSize` | `PaginatedResponse<EcommerceOrderDto>` | 200 | 403 sin tienda |
| GET /api/storefront/orders/{id} | sin cuerpo | `EcommerceOrderDto` | 200 | 403; 404 |
| GET /api/storefront/orders/attention-count | sin cuerpo | `OrderAttentionCountDto` (`Count`) | 200 | 403 sin tienda |
| GET /api/storefront/orders/{id}/attention-history | sin cuerpo | `List<OrderAttentionHistoryDto>` | 200 | 403; 404 |
| POST /api/storefront/orders/{id}/attention/resolve | `ResolveAttentionRequest` (`ExpectedReason`, `ExpectedRaisedAt?`, `StockRestores?`) | `EcommerceOrderDto` | 200 | 400 razón inválida o dominio; 403; 404; 409 |
| PUT /api/storefront/orders/{id}/status | `UpdateOrderStatusRequest` (`Status`) | `EcommerceOrderDto` | 200 | 400; 403; 404; 409 |

`EcommerceOrderDto` incluye `OrderToken`, `PaymentInReview`, datos de envío, `Items: EcommerceOrderItemDto` y, cuando hay, `Payments: OrderPaymentDto`.

### Público y marketplace

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| GET /api/public/stores | sin cuerpo | `List<StoreSummaryDto>` | 200 | — |
| GET /api/public/stores/{subdomain} | sin cuerpo | `PublicStoreDto` (campos públicos, sin datos fiscales) | 200 | 404 |
| GET /api/marketplace/search?query&lat&lng&page=1&pageSize=20 | `query`: `query`, `lat?`, `lng?`, `page`, `pageSize` | `PaginatedResponse<SearchResult>` (`Stores: StoreProductResult[]`) | 200 | 400 sin `query` |
| GET /api/marketplace/products/{productId}/stores | sin cuerpo | `List<StoreProductResult>` (`Stock`, `Price`, `Distance?`) | 200 | — |
| GET /api/config/features | sin cuerpo | `FeaturesConfigResponse` (`TaxesEnabled`, `WithdrawalRequestsEnabled`, `MarketplaceEnabled`, `StorefrontEnabled`, `DeploymentMode`, `InternationalTransferConsent`) | 200 | — |

### Consentimiento de transferencia internacional de datos

`GET /api/config/features` devuelve `internationalTransferConsent` (`InternationalTransferConsentConfig`):

```json
{
  "enabled": true,
  "provider": "Hostinger International Ltd.",
  "country": "Brasil",
  "textVersion": "2026-12-11",
  "text": "Consiento expresamente que mis datos personales se transfieran a Hostinger International Ltd., que aloja ArggonStores en Brasil, para que el servicio pueda funcionar (Ley 25.326, art. 12). Podés leer más en la Política de privacidad."
}
```

Cuando `Privacy:InternationalTransfer:Enabled` es `true` (`internationalTransferConsent.enabled: true`), los clientes deben mostrar `internationalTransferConsent.text` junto a una casilla obligatoria sin marcar y enviar `dataTransferConsentVersion` igual a `internationalTransferConsent.textVersion` en:

- `POST /api/account/register` (`CustomerRegisterRequest`)
- `POST /api/storefront/orders?subdomain=` (`CreateOrderRequest`)
- `POST /api/stores/register` (`CreateStoreDto`, validado después de la compuerta `MerchantAgreement:Published` y de `acceptTerms` / `acceptDpa`)

Si `dataTransferConsentVersion` falta, está vacío o no coincide con `internationalTransferConsent.textVersion`, los tres endpoints rechazan el pedido con **400 Bad Request** sin crear el cliente, el pedido (el carrito se conserva) ni la tienda:

| Código | Causa | `detail` / `error` (español) | `detailEn` (inglés, solo en alta de tienda) |
|---|---|---|---|
| `DataTransferConsent.Missing` | `dataTransferConsentVersion` omitido, `null` o en blanco | `Tenés que consentir la transferencia de tus datos personales para continuar. Marcá la casilla; si no la ves, recargá la página.` | `You have to consent to the transfer of your personal data to continue. Tick the box; if you cannot see it, reload the page.` |
| `DataTransferConsent.Outdated` | `dataTransferConsentVersion` difiere de `internationalTransferConsent.textVersion` | `El texto del consentimiento para transferir tus datos personales cambió. Recargá la página, leelo de nuevo y volvé a marcar la casilla.` | `The text of the consent to the transfer of your personal data changed. Reload the page, read it again and tick the box again.` |

Forma de la respuesta de error por endpoint:
- `POST /api/stores/register`: `ProblemDetails` RFC 9457 (`status: 400`, `code`, `detail`, `detailEn`).
- `POST /api/storefront/orders?subdomain=`: `ProblemDetails` RFC 9457 (`status: 400`, `code`, `detail`).
- `POST /api/account/register`: `{ "error": "<mensaje en español>" }` (`AccountController` mapea errores de validación a `error` en lugar de `ProblemDetails`).

Cuando `Privacy:InternationalTransfer:Enabled` es `false` (por ejemplo, en instancias self-hosted que mantienen los datos personales dentro del país), `GET /api/config/features` devuelve `internationalTransferConsent.enabled: false` (el resto de los campos sigue mostrando los metadatos configurados), y los tres endpoints ignoran `dataTransferConsentVersion` (puede omitirse, ser `null` o cualquier cadena) y no registran ninguna fila de consentimiento.

### Webhooks de Mercado Pago

| Endpoint | Pedido | Respuesta | Éxito | Errores |
|---|---|---|---|---|
| POST /api/webhooks/mercadopago | JSON crudo, parseado a `MercadoPagoWebhookNotification` (`Topic?`, `Action?`, `PaymentId?`, `UserId?`); sin DTO público | sin cuerpo | 200, también para notificaciones ignoradas | 400 JSON malformado; 403 firma inválida, vencida o `data.id` distinto; 413 cuerpo mayor a 64 KB; 503 tienda o `WebhookSecret` no resueltos |
| GET /api/webhooks/events/failed?take= | `query`: `take` (1..200, por defecto 50) | `List<FailedWebhookEventResponse>` (`Provider`, `ProviderReference`, `RetryCount`, `LastError`, `CreatedAt`, `UpdatedAt`) | 200 | 403 sin tienda |
| POST /api/webhooks/events/{id}/requeue | sin cuerpo | sin cuerpo | 200 | 403 sin tienda; 404; 409 si el evento no está `Failed` |

`FailedWebhookEventResponse` es un record privado de `WebhookEventsAdminController.cs:97`.

## Pendientes

- Las formas y los estados por endpoint están en [Formas de DTO y códigos de estado](#formas-de-dto-y-códigos-de-estado). Generarlas desde OpenAPI/Swagger sigue abierto (issue #902).
- TODO: colección de Postman en `postman/`: confirmar si está al día.
