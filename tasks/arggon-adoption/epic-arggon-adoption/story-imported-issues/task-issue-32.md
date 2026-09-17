---
type: task
status: in_progress
id: task-issue-32
title: "issue #32: API: evaluar atenuación de enumeración de stock exacto vía rechazos de carrito (availableQuantity)"
assignee: Arggon
branch: feat/task-issue-32
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T17:59:20.532Z"
issue: 32
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-32
---
## Contexto
Hallazgo del security review de #291 (PR #381): el endpoint `POST /api/storefront/carts` (anónimo, rate-limited con `CartPolicy`) ahora reporta `availableQuantity` exacto en el rechazo. Un llamador anónimo puede enumerar el stock vivo exacto de cualquier producto por bisección de cantidades. No es regresión de clase (el body anterior ya filtraba nombre de producto), pero sí un incremento de exposición: el stock exacto es información competitivamente sensible.

## Propuesta
Evaluar reportar `min(available, requested)` (el cliente solo necesita "ajustar a N") o buckets ("≤5"), o documentar explícitamente el trade-off en `design.md`/threat model. El rate limit existente mitiga pero no previene.

## Referencia
- Security review rama `arggon/issue-291-structured-cart-errors`, hallazgo NIT/MEDIUM sobre `CartService.cs` metadata.
- Relacionado: #362 (acotar cantidad superior de líneas).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #32

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (a) - reportar min(available, requested) en la metadata de rechazo por stock: el cliente solo necesita el valor de ajuste, y desaparece la enumeracion de stock exacto sin perdida de UX. Server (CartService) + ajuste del mensaje/accion client + tests.
