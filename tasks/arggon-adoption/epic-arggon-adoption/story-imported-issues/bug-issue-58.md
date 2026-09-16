---
type: bug
status: done
id: bug-issue-58
title: "issue #58: Guest cart: error 400 en POST /api/storefront/carts y 404 posterior al eliminar ('No se pudo guardar el carrito')"
assignee: Arggon
branch: fix/bug-issue-58
parent: story-imported-issues
labels: [bug, api]
created: "2026-09-16"
updated: "2026-09-16"
issue: 58
---
### Problema
Detectado en el smoke manual de #278. Checkout de invitado en la tienda principal muestra "No se pudo guardar el carrito": `400` en `POST /api/storefront/carts?subdomain=principal` (persistencia de carrito invitado) y un `404` posterior al eliminar el carrito. El checkout igualmente se completa, pero la persistencia/limpieza del carrito invitado falla.

### Solución propuesta
- Diagnosticar la validación que rechaza el POST (payload, subdomain, anonymous id) y el 404 en delete (carrito ya eliminado / id inexistente).
- Corregir y silenciar el toast si la falla es esperada/benigna.

### Verificación
- Test de integración del endpoint + smoke manual de checkout invitado.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #58

---
### Acceptance
- [x] Causa raíz 400 diagnosticada: `CartService.UpsertCartAsync` rechazaba el upsert COMPLETO con `400 "One or more products are unavailable."` si CUALQUIER línea referenciaba un producto no comprable en la tienda (inactivo / sin stock en la tienda / sin precio). El cliente re-envía todas las líneas persistidas en cada sync, así que una línea huérfana de localStorage (p. ej. tras re-seed con ids nuevos) envenenaba toda la persistencia del carrito invitado y disparaba el toast "No se pudo guardar el carrito".
- [x] Causa raíz 404 diagnosticada (reproducida contra API real sembrada): `OrderService.CreateOrderAsync` elimina el carrito servidor dentro de su transacción; el checkout luego llamaba `ClearCart()` que emite `DELETE /api/storefront/carts/{id}` → 404 garantizado (doble delete).
- [x] Fix 400: `CartService.UpsertCartAsync` ahora descarta las líneas no comprables y persiste el resto; si no queda ninguna línea válida sigue respondiendo `400 "One or more products are unavailable."`. Errores accionables (stock insuficiente con códigos estructurados, cantidad inválida) se mantienen como 400.
- [x] Fix 404: nuevo `IStorefrontCartState.ClearCartAfterOrder()` limpia items/identidad local SIN llamar DELETE; `StorefrontCheckout.SubmitOrder` lo usa tras crear la orden. El DELETE genuino mantiene su contrato (204; 404 tratado como confirmación).
- [x] Toast: las rutas benignas ya no producen error; los toasts se reservan para fallos reales (sin cambios de UI necesarios).
- [x] Tests: integración `UpsertCart_MixedAvailableAndUnavailableProducts_PersistsAvailableLinesOnly`, `DeleteCart_AfterOrderCreation_Returns404_CartConsumedByOrder`, `DeleteCart_ExistingCart_Returns204AndCartIsGone` (Api.Tests); bUnit `ClearCartAfterOrder_...` (StorefrontCartStateTest) y checkout verifica `ClearCartAfterOrder` en vez de `ClearCart` (StorefrontCheckoutTest). Suite completa verde: Api.Tests 977 passed, Web.Tests 825 passed.

### 2026-09-16 @Arggon
Fix en draft PR #109 (fix/bug-issue-58): 400 = upsert completo rechazado por una línea huérfana no comprable (ahora se descarta la línea y se persiste el resto; carrito 100% no comprable sigue en 400). 404 = doble delete (CreateOrderAsync ya elimina el carrito; el checkout ahora limpia local con ClearCartAfterOrder sin DELETE). Api.Tests 977 / Web.Tests 825 verdes.
### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #109: 400 era rechazo all-or-nothing del upsert ante cualquier línea no comprable (línea stale de localStorage envenenaba todo el carrito invitado) — ahora se filtran y persisten las válidas (400 solo si nada queda); 404 era doble delete (orden consume el carrito + ClearCart()) — resuelto con ClearCartAfterOrder local sin DELETE; contrato DELETE intacto (404 = ya eliminado). 977 Api.Tests + 825 Web.Tests. Pendiente del ítem: smoke manual de checkout invitado post-merge.

### 2026-09-16 @Arggon
Smoke E2E post-merge (delegado, PASS): checkout invitado completo contra stack fresco (dev @ df5cd21) en /storefront/principal — POST /api/storefront/carts 201 (sin 400s), orden 201, cero toast 'No se pudo guardar el carrito', cero DELETE post-orden (la llamada cliente se eliminó). Evidencia: /tmp/smoke-s1-*.png. Anomalías preexistentes fuera de alcance: payment-preference 400 por MercadoPago no configurado en dev (degradación graceful); SyntaxError benigno de importmap al boot; 401 esperado del probe refresh de invitado.
