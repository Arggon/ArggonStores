---
type: task
status: in_progress
id: task-issue-30
title: "issue #30: API: aplicar rate limiting (CartPolicy) a DELETE /api/storefront/carts/{id}"
assignee: Arggon
branch: feat/task-issue-30
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:59:57.619Z"
issue: 30
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-30
---
## Problema

Hallazgo del code review de seguridad del PR #386 (issue #292): `DELETE /api/storefront/carts/{id}` (`StorefrontController.cs`, acción `HttpDelete("carts/{id:guid}")`) **no tiene** `[EnableRateLimiting]`, a diferencia de `POST /api/storefront/carts` que ya usa `CartPolicy` (fixed window 60 req / 15 min).

El cliente agrava la exposición: `StorefrontCartState` retiene `_currentCartId` y reintenta el delete una vez por cada sync de carrito vacío, amplificando tráfico DELETE sin limiter.

## Propuesta

- Aplicar `[EnableRateLimiting("CartPolicy")]` al endpoint DELETE (o una política dedicada si se justifica una ventana distinta).
- Cobertura análoga a #288 (OrderPolicy en POST orders).

## Contexto

- Follow-up identificado durante la implementación de #292 (change `disable-cart-retry-sync-button`).
- Relacionado: #374 (robustez de la infraestructura de rate limiting), #375 (extracción de la config de rate limiting de Program.cs).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #30

## Acceptance

- [x] `DELETE /api/storefront/carts/{id:guid}` lleva `[EnableRateLimiting("CartPolicy")]` (misma política que POST carts; fixed window 60 req / 15 min, partición por IP).
- [x] Tests: delete normal pasa (204), exceder el presupuesto devuelve 429 con `Retry-After` y cuerpo `retryAfter`; partición por `X-Forwarded-For` verificada (`CartRateLimitTests`, 8/8 green; suite completa 1012/1012).
- [x] Sin cambios en upsert ni en otras acciones del controlador.
- Nota cliente: `StorefrontCartState` reintenta el delete solo una vez por sync de carrito vacío (event-driven, sin bucle); un 429 cae en el catch genérico y queda como reintento pendiente por sync — aceptable, no se tocó.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #131: CartPolicy (60/15min per-IP, misma que POST) sobre DELETE carts; tests de 429+Retry-After y partición por X-Forwarded-For; hallazgo documentado: 404s idempotentes consumen presupuesto (limiter cuenta pre-action) — esperado para sizing. Cliente reintenta el delete 1 vez por sync (event-driven, sin loop) — seguro hoy.
