---
type: task
status: in_progress
id: task-back-off-client-cart-delete-on-429
title: Back off client cart delete on 429
assignee: Arggon
branch: feat/task-back-off-client-cart-delete-on-429
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:48:35.074Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-back-off-client-cart-delete-on-429
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-back-off-client-cart-delete-on-429.md
  Leaves live only under a story. id is the filename stem: task-back-off-client-cart-delete-on-429.
  CLI `arggon create task back-off-client-cart-delete-on-429` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Back off client cart delete on 429

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] A 429 on the empty-cart cart DELETE (DELETE /api/storefront/carts/{id} rejected by CartPolicy) arms the existing backoff window (`ApplyRateLimitBackoff` / `_rateLimitedUntil`) honoring Retry-After — behavior verified as already implemented in `StorefrontCartState.cs` (issue #45 machinery, commit 09c57b11); no prod-code change needed.
- [x] The Retry-After numeric-seconds form is pinned by a test on the delete path: paced cart-level message, window armed 30s, retained cart id as retry handle, retry suppressed inside the window, delete retried against the SAME id after the window (`EmptyCartDelete_429WithRetryAfter_SuppressesDeleteRetryUntilWindowPasses`).
- [x] The Retry-After HTTP-date form is pinned by a new test on the delete path: window arms to `retryAt - now`, retry suppressed inside the window, retried after it (`EmptyCartDelete_429WithHttpDateRetryAfter_ArmsWindowAndSuppressesDeleteRetryUntilDate`).
- [x] A 429 WITHOUT a usable Retry-After on the delete path never arms the window: generic `cart-sync-failed` error, retained identity, and the next sync retries the delete ungated (`EmptyCartDelete_429WithoutRetryAfter_KeepsGenericPendingDeletePath`).
- [x] The benign post-order handling is untouched: `ClearCartAfterOrder` issues no DELETE and the delete-path 404 keeps releasing the cart identity (`ClearCartAfterOrder` tests still green).
- [x] Full Web suite green: 1324 passed / 0 failed (baseline before pinning tests: 1322).


## Notes

### 2026-09-17 @Arggon
Origen: review de PR #131 (task-issue-30). Tras el CartPolicy en DELETE, el cliente reintenta el delete en el próximo sync (una vez por sync, event-driven). Hoy es seguro (presupuesto 60/15min vs 1 delete/sync), pero un backoff explícito al 429 (honrando Retry-After, que ApiException ya expone desde #112) sería más limpio. Evaluar junto con task-issue-45 (Retry-After del CartPolicy).

### 2026-09-18 @Arggon
Verificación y cierre (agente de continuación): se verificó el trabajo del agente previo y se completaron los pasos finales. El commit bebcab2f pinea el contrato de backoff 429 del DELETE de carrito vacío sin tocar código de producción — el backoff ya estaba implementado (issue #45: TryGetCartRateLimitDelay parsea Retry-After numérico y HTTP-date; el catch del delete llama ApplyRateLimitBackoff y el gate _rateLimitedUntil suprime el retry retenido; StorefrontCartState.cs:678-741, 967-1009). Tests: EmptyCartDelete_429WithRetryAfter_SuppressesDeleteRetryUntilWindowPasses (numérico, preexistente), EmptyCartDelete_429WithHttpDateRetryAfter_ArmsWindowAndSuppressesDeleteRetryUntilDate (HTTP-date, nuevo: ventana = retryAt - now, retry suprimido dentro de la ventana, reintento contra el MISMO id después) y EmptyCartDelete_429WithoutRetryAfter_KeepsGenericPendingDeletePath (sin header: cart-sync-failed genérico, sin ventana, próximo sync reintenta sin gate). Verificación: dotnet build 0 errores; suite Web.Tests completa 1324 passed / 0 failed (ClearCartAfterOrder sigue sin emitir DELETE). Acceptance checklist completada en bebcab2f. PR abierto contra dev.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #437 — pinning puro sin cambios de producción (backoff 429 del delete ya implementado por la maquinaria de #365, verificado con referencias de línea); 3 tests cubren Retry-After numérico/HTTP-date/sin-header con ventana+supresión+reintento same-id; suite 1324/1324 (baseline 1322). Mergeado en dev. Nota operativa: el agente reportó stall de 31min del testhost por contención de CPU con agentes paralelos y un pkill accidental que interrumpió un run del worktree hermano (#428) — ya notificado a ese agente para re-ejecutar sus gates.
