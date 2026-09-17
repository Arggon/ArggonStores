---
type: task
status: in_progress
id: task-issue-46
title: "issue #46: API: acotar cantidad superior de líneas de carrito (hoy solo limita el stock)"
assignee: Arggon
branch: feat/task-issue-46
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:04.849Z"
issue: 46
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-46
---
### Problema
La única cota superior para `Quantity` en `CartService.UpsertCartAsync` (src/api/ArggonStores.Application/Cart/CartService.cs ~líneas 115-135) es el stock disponible. Un stock mal configurado permitiría cantidades absurdas (p. ej. 999999999999.99) que pasan la validación de decimales.

### Contexto
Hallazgo BAJO (preexistente) del code review de seguridad del PR #360 (issue #285). La integridad de cálculos no está comprometida (Money.Round + stock check previo), pero un límite explícito haría el contrato más defendible.

### Sugerencia
Rechazar `Quantity` sobre un máximo explícito (p. ej. 10_000) con mensaje de validación, o definir el límite por tipo de unidad (peso vs unidad).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #46

### Acceptance
- [x] `CartService.MaxQuantityPerLine = 10_000` (un solo tope para unidad y peso; peso ya limitado a 2 decimales). Validado por línea ANTES de la comparación de stock: sobre el tope se reporta el tope, no falta de stock.
- [x] Error tipado `CartErrorCodes.QuantityTooLarge` ("quantity-too-large") con metadata `productId`, `requestedQuantity`, `maxQuantity` (espejo del contrato TooManyLines de PR #126).
- [x] Cliente Blazor (`StorefrontCartState.RecordLineErrorFromSyncFailure`) mapea el código a mensaje claro en español; sin acción de ajuste-por-stock.
- [x] Tests unitarios: cantidad == tope aceptada; tope+1 rechazada con código+metadata incluso con stock insuficiente (rechazo antes del stock check). Test de integración vía controller: 400 + ProblemDetails con `code` y `maxQuantity` top-level (RFC 9457).
- [x] `dotnet build` 0 errores; suite completa `tests/ArggonStores.Api.Tests` verde (1017/1017, dos corridas consecutivas).


### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #138: cap 10000 por línea (ambos tipos) validado ANTES del stock check (un over-cap reporta el cap, no un misleading insufficient-stock); código QuantityTooLarge + metadata maxQuantity/productId/requestedQuantity espejando TooManyLines; cliente mapea a mensaje dedicado sin acción de ajuste. Boundary unit + integración 400 con extensiones top-level. 1017/1017.
