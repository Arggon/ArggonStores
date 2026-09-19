---
type: task
status: done
id: task-per-store-delivery-and-paynow-gating
title: Per-store delivery toggle (admin panel) + storefront gating of pay-now when MercadoPago is disabled (reqs 1+2)
assignee: Arggon
branch: feat/task-per-store-delivery-and-paynow-gating
parent: commerce-capabilities-per-store-unified-auth-ux
labels: [ecommerce, api, blazor]
created: "2026-09-19"
updated: "2026-09-19"
worktree_path: /home/arggon/Projects/ArggonStores-task-per-store-delivery-and-paynow-gating
---

<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/commerce-capabilities-per-store-unified-auth-ux/task-per-store-delivery-and-paynow-gating.md
  Leaves live only under a story. id is the filename stem: task-per-store-delivery-and-paynow-gating.
  CLI `arggon create task per-store-delivery-and-paynow-gating` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Per-store delivery toggle (admin panel) + storefront gating of pay-now when MercadoPago is disabled (reqs 1+2)

## Context

R1: cada tienda debe poder activar/desactivar las ventas con delivery desde su
panel de administración, replicando la forma del toggle per-store de MercadoPago.
R2: si MercadoPago está deshabilitado en una tienda, el storefront no debe
mostrar la opción "pagar ahora" en el checkout.

Implementado como `StoreSettings.DeliveryEnabled` (bool NOT NULL, default true —
el toggle sólo apaga, nunca silencia delivery en tiendas existentes), espejando
el patrón MP: entidad → migración EF → DTOs compartidos → service (update parcial
null=sin cambio) → `PUT /api/stores/{id}/settings` (Manager + RequireStore) →
switch en `StoreSettings.razor` junto al de MP. Exposición pública vía
`PublicStoreDto.DeliveryEnabled/.MercadoPagoEnabled` (default true: fail-open en
UI ante caché/WASM viejo; el API sigue fail-closed server-side). Gating en el
storefront: `StorefrontCheckout` resuelve el payload público (cacheado) y oculta
el select de Entrega (fuerza Pickup) y salta el payment-preference call cuando
MP está off; `StorefrontOrderConfirmation` oculta "Pagar Ahora" (criterio sobre
su parámetro `Store` existente) y muestra el path alternativo (coordinar pago con
el vendedor). Gating server-side de delivery: `StorefrontController.CreateOrder`
rechaza Delivery (400) para tiendas con delivery off; el gating server-side de MP
ya existía vía `StoreMercadoPagoResolver` (toggle off ⇒ sin credenciales ⇒ 400 en
payment-preference). Spec: `docs/specs/spec-store-commerce-capabilities-140.md`.
Zona congelada respetada: ni `Pages/Storefront.razor(.cs)` ni `StorefrontCatalog*`
tocado — el checkout se auto-abastece de capacidades sin nuevos parámetros.

## Acceptance

- [x] Toggle "Ventas con delivery" por tienda en el panel admin (StoreSettings), persistido en `StoreSettings.DeliveryEnabled` (PUT settings, Manager-only) — smoke: toggle off → `deliveryEnabled:false` en GET settings y en payload público
- [x] Default no destructivo: filas pre-toggle y stores sin fila de settings reportan delivery enabled (migración `AddDeliveryEnabledToStoreSettings` con `defaultValue: true`; mapper fail-open)
- [x] Storefront oculta la opción Delivery cuando está deshabilitada (sin select de Entrega ni campos de envío) y la orden se crea como Pickup — smoke + bUnit
- [x] API rechaza órdenes Delivery para tiendas con delivery off (400, sin orden creada) — integración + smoke curl
- [x] Storefront no muestra "Pagar Ahora" cuando MP está off por tienda: el checkout no llama payment-preference y la confirmación oculta el botón mostrando el path de coordinación de pago — smoke + bUnit
- [x] Storefront mantiene el flujo actual (Entrega + Pagar Ahora) cuando ambos están on — bUnit + smoke (MP on vía credenciales manuales del panel)
- [x] Payload público expone `deliveryEnabled`/`mercadoPagoEnabled` por tienda — integración PublicControllerTests
- [x] Tests: Api.Tests unit (StoreSettingsServiceTests) + integración (StoreSettingsEndpointsTests, PublicControllerTests, OrderServiceTests) + bUnit (StorefrontCheckoutTest, StorefrontOrderConfirmationTest); suite Web 1419/1419, suite Api 1104/1104
- [x] Spec conductual `spec-store-commerce-capabilities-140` creada y validada (`arggon spec validate` ok), viaja en este PR
- [x] Smoke Playwright del storefront con los 3 estados (delivery on/off × MP on/off) y restauración del estado

## Notes

### 2026-09-19 @Arggon
Requisitos originales del producto (2026-09-19): (R1) 'Necesitamos agregar una opcion para que cada tienda desde su panel de administracion puedan activar o desactivar las ventas con delivery. Similar a como ya se hace con las ventas por mercadopago.' (R2) 'si el pago por mercadopago esta deshabilitado en una tienda, las ventas por del ecommerce/storefront no deberia mostrar la opcion de pagar ahora.'

- Stack de smoke propio quedó levantado para re-verificación del coordinator:
  Postgres `arggon-smoke-pg` (:55432), API :5005, Blazor :8085 (subdomain
  `principal`, login admin/admin123). Puertos 5000/8080 ocupados por un stack
  ajeno — no tocar.
- `dotnet ef` requiere `ConnectionStrings__DefaultConnection` (env var) aunque sea
  dummy; `dotnet run` de API/Blazor necesita `--no-launch-profile` para respetar
  `ASPNETCORE_URLS`.

### 2026-09-19 @Arggon
Smoke Playwright completado (stack propio: Postgres :55432, API :5005, Blazor :8085 - 5000/8080 ocupados por stack ajeno; WASM wwwroot/appsettings.Development.json apuntado temporalmente a :5005 y restaurado). Resultados: (1) SEED delivery-on/MP-off: checkout muestra select Entrega + campos de envio; orden Pickup confirmada -> confirmacion SIN Pagar Ahora, copy de coordinacion de pago y SIN preference call. (2) ADMIN UI: panel muestra Ventas con delivery con switch junto a Mercado Pago; toggle off + Guardar -> GET settings deliveryEnabled:false y payload publico delivery:false. (3) DELIVERY OFF: checkout sin select de Entrega ni campos de envio; orden creada como Pickup (DB: FulfillmentMethod=0, StoreSettings.DeliveryEnabled=f); API rechaza POST de orden Delivery con HTTP 400 sin crear orden. (4) MP ON via credenciales manuales del panel: payload publico mp:true; nueva orden -> confirmacion muestra Pagar Ahora (gateway falla con token dummy: banner esperado, comportamiento preexistente). (5) Estado final restaurado (delivery on, mp off). Gates: build 0 errores; Web 1419/1419; Api.Tests 1104/1104; spec validate ok. Nota: el endpoint publico tiene output-cache de 60s (cache-buster con query param al re-verificar).

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED con verificación independiente completa. PR #478 — patrón MP replicado fielmente (StoreSettings 1:1 + migración default true no destructiva); fail-open en payload público vs fail-closed en API (distinción correcta); GetAsync read-only para paths públicos (GetOrEnsure escribe — buen catch); mapper con el mismo criterio del resolver. VERIFICACIÓN PROPIA (browser + API): R2 end-to-end — confirmación de orden SIN 'Pagar Ahora' con MP off; R1 — switch 'Ventas con delivery' en panel, toggle off persistido (payload público), checkout resultante sin opción de entrega NI campos de envío (re-check determinístico limpio), pickup forzado; API delivery-off rechaza órdenes Delivery (integración del agente); estado restaurado. Suites 1419/1419 + 1104/1104. Mergeado en dev. Requisitos R1+R2 del producto cumplidos.

### 2026-09-19 @Arggon
Nota post-merge (reporte del producto 2026-09-20): tras togglar delivery off desde el panel, un checkout en la MISMA sesión/navegación previa puede seguir ofreciendo delivery por hasta ~60s (output-cache del endpoint público) + TTL del QueryCacheService cliente (el checkout se auto-abastece del payload cacheado). Se autodisuelve al expirar las ventanas y la API fail-closes (400 a orden Delivery con delivery off), por lo que no hay estado inconsistente posible — solo una ventana de UX. Si se quiere eliminar la ventana: endpoint de capabilities sin output-cache para el checkout +/o evicción del cache entry al guardar settings. Registrado como consideración conocida, sin follow-up activo por ahora.
