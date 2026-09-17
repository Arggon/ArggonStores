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

## Acceptance

- [x] Server: `CartService.UpsertCartAsync` emits `availableQuantity = min(available stock, requested quantity)` in the `insufficient-stock` rejection metadata — the adjust-to value, never a raw live-stock readout above what the caller's request implies (`src/api/ArggonStores.Application/Cart/CartService.cs`).
- [x] Contract doc: `CartSyncErrorMetadata.AvailableQuantity` remarks record the adjust-to semantics (task-issue-32).
- [x] Client verified unchanged (no behavior change needed): the rejection only fires when requested > available, so min = available in every emitted rejection — the "pediste X, solo quedan Y" copy stays true (Y = min = available) and `ApplyServerQuantity`'s retry target always succeeds. Documented in code comments (`StorefrontCartState.cs`) and the PR.
- [x] Weight products: same min semantics (requested 2.5 vs stock 1.3 → 1.3), pinned by unit and integration tests.
- [x] Tests: unit (`CartServiceUnitTests`) + integration (`CartServiceTests`) pin min semantics (stock 3/requested 5 → 3; stock 5/probe 8 → 5), and acceptance when stock suffices or exactly meets the request (no rejection, no disclosure). Client suites pass unchanged — every Web fixture already uses available < requested.
- [x] Specs updated: `spec-controller-error-handling-038` (emission contract: adjust-to value + recorded security trade-off note, new acceptance scenarios), `spec-storefront-cart-sync-feedback-117` (consumption cross-reference). `arggon spec validate` clean.
- [x] `dotnet build` green; `dotnet test tests/ArggonStores.Api.Tests` and `dotnet test tests/ArggonStores.Web.Tests` green.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED CON MATIZ IMPORTANTE. PR #197: min(available, requested) implementado en server + contract docs en Shared y specs 038/117. MATIZ DE HONESTIDAD que el agente documento sin overclaim: como el rechazo solo se emite cuando available < requested, min == available en TODA emision - el cambio es de semantica de contrato y acota defensivamente emisiones futuras, pero NO elimina numericamente la enumeracion (un sondeo con Q=10000 sigue revelando el valor exacto de ajuste, que iguala el stock vivo); el residual queda acotado por CartPolicy. Si se quiere eliminacion estricta, la alternativa rechazada (buckets tipo <=5) seria una decision de producto adicional. Presentar este matiz al producto en el informe.
