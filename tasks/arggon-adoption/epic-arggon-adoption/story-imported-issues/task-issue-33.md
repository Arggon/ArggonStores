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

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #33
