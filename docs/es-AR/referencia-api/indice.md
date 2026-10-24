# Referencia de la API HTTP de ArggonStores

> Estado: primera versión (issue #902). Describe solo lo que hace el código en `dev`. Lo que no verificamos queda como **TODO**.
> Versión en inglés: [docs/en/api-reference/README.md](../../en/api-reference/README.md).

Esta referencia es un **mapa de endpoints** agrupado por controlador: método, ruta, autenticación, rol, alcance de tienda y límite de pedidos. Las formas exactas de cada DTO quedan para una segunda pasada (ver [Pendientes](#pendientes)). Si tenés el entorno de desarrollo levantado, Swagger UI está disponible solo en Development (`src/api/ArggonStores.Api/Program.cs:597-600`).

## Cómo leer las tablas

- **Auth**
  - `anónimo`: `[AllowAnonymous]`.
  - `staff`: JWT de personal. La política por defecto rechaza tokens de cliente (`Program.cs:369-384`).
  - `Manager`, `Cashier`: roles del JWT de personal.
  - `cliente`: política `Customer` (claim `SubjectType` de cliente, `Program.cs:374`).
- **Tienda**: `[RequireStore]` (`Filters/RequireStoreAttribute.cs:10-38`). Exige que el token tenga la tienda del usuario; si no, devuelve **403**. Si la ruta tiene el parámetro indicado (por defecto `storeId`, o `id` cuando se aclara), tiene que ser tu tienda o devuelve **403**. Se saltea en endpoints anónimos.
- **Límite**: política de `RateLimiting/RateLimiterPolicyExtensions.cs` (ver [Límites](#límites-de-pedidos)). "—" significa sin política propia.
- Las rutas de esta tabla son relativas a la API (`/api/...`).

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
| GET | /api/account/me | cliente | AuthenticatedApi | :152-155 |
| PUT | /api/account/profile | cliente | AuthenticatedApi | :164-168 |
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
| GET | /api/stores | Manager (devuelve **todas** las tiendas, ver [Seguridad](#observaciones-de-seguridad)) | — | :63-69 |
| GET | /api/stores/{id} | staff, `id` = tu tienda | — | :71-73 |
| GET | /api/stores/{id}/settings | staff, `id` = tu tienda | — | :82-84 |
| PUT | /api/stores/{id}/settings | Manager, `id` = tu tienda | — | :95-98 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/authorize | Manager, `id` = tu tienda | AuthenticatedApi | :128-132 |
| GET | /api/stores/{id}/settings/mercadopago/oauth/start?ticket= | anónimo (usa ticket) | PublicRead | :165-168 |
| GET | /api/stores/settings/mercadopago/oauth/callback | anónimo | PublicRead | :196-199 |
| GET | /api/stores/subdomain/{subdomain} | staff | — | :264-265 |
| POST | /api/stores | Manager | — | :274-276 |
| POST | /api/stores/register | anónimo (alta de tienda) | Register | :292-295 |
| PUT | /api/stores/{id} | Manager, `id` = tu tienda | — | :312-315 |
| DELETE | /api/stores/{id} | Manager, `id` = tu tienda | — | :327-330 |
| GET | /api/stores/{storeId}/version | staff, tu tienda | — | :339-340 |
| GET | /api/stores/{storeId}/products | staff, tu tienda | — | :346-347 |
| POST | /api/stores/{storeId}/products | Manager, tu tienda | — | :359-361 |
| DELETE | /api/stores/{storeId}/products/{productId} | Manager, tu tienda | — | :373-375 |
| GET | /api/stores/{storeId}/inventory | staff, tu tienda | — | :384-385 |
| GET | /api/stores/{storeId}/inventory/{productId} | staff, tu tienda | — | :391-392 |
| PUT | /api/stores/{storeId}/inventory/{productId} | Manager, tu tienda | — | :401-403 |
| PUT | /api/stores/{storeId}/products/{productId}/price | Manager, tu tienda | — | :415-417 |
| GET | /api/stores/{storeId}/products/{productId}/price-history | Manager, tu tienda | — | :439-441 |

## Tienda online — `StorefrontController` (`src/api/ArggonStores.Api/Controllers/StorefrontController.cs`)

| Método | Ruta | Auth | Límite | Línea |
|---|---|---|---|---|
| GET | /api/storefront/products | anónimo (con caché) | PublicRead | :65-71 |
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

Sin `[RequireStore]` en el controlador. TODO: documentar cómo se resuelve la tienda (subdominio vía `SubdomainMiddleware` o claim) y el header del token de pedido.

## Público y marketplace

| Método | Ruta | Auth | Límite | Archivo:línea |
|---|---|---|---|---|
| GET | /api/public/stores | anónimo (con caché) | PublicRead | PublicController.cs:18,58-62 |
| GET | /api/public/stores/{subdomain} | anónimo (con caché) | PublicRead | PublicController.cs:18,38-39 |
| GET | /api/marketplace/search?query&lat&lng&page=1&pageSize=20 | anónimo; 400 si falta `query` | PublicRead | MarketplaceController.cs:26-40 |
| GET | /api/marketplace/products/{productId}/stores | staff | — | MarketplaceController.cs:43-48 |
| GET | /api/config/features | anónimo | — | FeaturesConfigController.cs:16-29 |

## Webhooks de Mercado Pago

| Método | Ruta | Auth | Límite | Archivo:línea |
|---|---|---|---|---|
| POST | /api/webhooks/mercadopago | anónimo, validado por firma; cuerpo máx. 64 KB (413) | Webhook | MercadoPagoWebhookController.cs:15-63 |
| GET | /api/webhooks/events/failed?take= | Manager + `[RequireStore]` | — | WebhookEventsAdminController.cs:12-31 |
| POST | /api/webhooks/events/{id}/requeue | Manager + `[RequireStore]` | — | WebhookEventsAdminController.cs:12-14,61-62 |

## Errores

- **Errores de dominio** (`Extensions/ErrorHttpMapper.cs:9-63`): Conflict → **409** con texto; NotFound → **404** sin cuerpo; Validation → **400**. Una validación con código devuelve ProblemDetails (RFC 9457) con la extensión `code` y metadatos extra. Si no tiene código, devuelve el texto plano (compatibilidad). Cualquier otro error → **500** con texto.
- **Excepción no controlada** (`Program.cs:560-583`): **500** con `{ "error": "Internal Server Error", "statusCode": 500, "traceId": "..." }`.
- **401/403**: sin token o rol → 401/403 de ASP.NET; `[RequireStore]` → 403.

## Límites de pedidos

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

## Observaciones de seguridad

Las mandamos a revisar; no cambian lo que hace el código hoy.

1. `GET /api/stores` (`StoresController.cs:63-69`) llama a `GetAllAsync` sin filtrar por tienda: cualquier Manager con tienda ve todas las tiendas de la plataforma (`StoreSummaryDto`). Ya reportado en el PR #909.
2. `GET /api/stores/subdomain/{subdomain}` (`:264-271`) no tiene `ParameterName`: cualquier usuario de staff puede leer el `StoreDto` completo de otra tienda por subdominio. TODO: comparar contra `/api/public/stores/{subdomain}`.
3. `POST /api/stores` (`:274-276`) deja que un Manager cree otra tienda. TODO: confirmar si es intencional.
4. `CashController`, `CategoriesController`, `StorefrontController` (endpoints de staff) y `MarketplaceController` no tienen `[RequireStore]`. TODO: verificar que el servicio filtre por la tienda del token.
5. `POST /api/auth/logout` es anónimo: depende de que el refresh token del cuerpo sea válido (`AuthController.cs:85-88`).

## Pendientes

- TODO: formas de los DTO de pedido/respuesta por endpoint (en `src/shared` y `src/api/.../Contracts`). Evaluar generarlas desde OpenAPI/Swagger en vez de escribirlas a mano (pregunta abierta del issue #902).
- TODO: códigos de estado por endpoint más allá del mapeo general.
- TODO: colección de Postman en `postman/`: confirmar si está al día.
