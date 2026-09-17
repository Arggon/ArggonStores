---
type: task
status: in_progress
id: task-issue-33
title: "issue #33: API/Shared: consumir o documentar metadata write-only productId/requestedQuantity en rechazos de carrito"
assignee: Arggon
branch: feat/task-issue-33
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:42:55.703Z"
issue: 33
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-33
---
## Contexto
Follow-up de #291 (PR #381): `CartSyncErrorMetadata.ProductId` y `RequestedQuantity` se emiten en las extensions del ProblemDetails de `POST /api/storefront/carts`, pero ningún cliente los lee hoy (contrato cubierto por tests de integración).

## Opciones
1. Consumirlos en el cliente: mapear el error de línea por `productId` del rechazo en vez del `line.ProductId` local (más robusto ante merges de líneas), y usar `requestedQuantity` para mensajes "pediste X, hay Y".
2. Si se decide que no aportan, retirarlos del payload (cambio de contrato, requiere actualizar spec `controller-error-handling`).

## Referencia
Dead-code review rama issue-291: constantes write-only en `src/shared/ArggonStores.Shared/Cart/CartSyncErrorMetadata.cs`.

## Acceptance

- [x] Audit recorded: the API emits `productId`/`requestedQuantity` (insufficient-stock, quantity-too-large), `availableQuantity` (insufficient-stock), `maxLines` (too-many-lines) and `maxQuantity` (quantity-too-large); the client consumed only `code` + `availableQuantity` (+ ProblemDetails `detail`), so `productId`/`requestedQuantity` were write-only (as were `maxLines`/`maxQuantity`).
- [x] Choice: CONSUME (body option 1). `StorefrontCartState.RecordLineErrorFromSyncFailure` now attributes a coded rejection to the line named by the server's `productId` metadata (falling back to the pending mutation's line when absent/unresolvable) — fixes real misattribution, since the whole-cart upsert can fail on a stale line while the buyer edits a different, in-stock product; the adjust/remove recovery actions follow the correct line automatically. `requestedQuantity` upgrades the insufficient-stock copy to "pediste X … solo quedan Y".
- [x] Contract documented: XML docs on every `CartSyncErrorMetadata` key (emitting codes, JSON type, consumer, fallback semantics; `maxLines`/`maxQuantity` marked informational-but-pinned, removal is a contract change); spec `storefront-cart-sync-feedback-117` requirement extended with the attribution rule + requested-quantity copy and 3 new Given/When/Then scenarios.
- [x] Tests: 6 new `StorefrontCartStateTest` cases (misattribution via insufficient-stock and via quantity-too-large, requested-quantity copy, bare-copy fallback without requestedQuantity, unknown-product fallback, malformed-productId fallback); existing no-metadata tests pin the fallback path. `dotnet test tests/ArggonStores.Web.Tests`: 1244/1244 green.
- [x] `dotnet build` at root: 0 errors; `arggon spec validate` ok; `dotnet format --verify-no-changes` clean.

---
_Done via PR referencing task-issue-33 (draft, base dev, not merged by subagent)._

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #33

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #192: auditoria confirmo productId/requestedQuantity write-only (y maxLines/maxQuantity tambien); decision CONSUMIR con razonamiento solido - el upsert manda el carrito completo y el server valida en orden, asi que la linea fallida NO es necesariamente la mutada: la atribucion por productId arregla una real malatribucion de errores y acciones de recovery; requestedQuantity mejora el copy (pediste X, quedan Y). Contract XML por key en CartSyncErrorMetadata + spec 117 con 3 escenarios. 6 tests (misatribucion, fallbacks). 1244/1244. Smoke real-browser del escenario craftado quedara a criterio del reviewer (bUnit cubre la superficie).
