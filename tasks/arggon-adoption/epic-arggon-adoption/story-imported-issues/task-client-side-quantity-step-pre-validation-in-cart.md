---
type: task
status: in_progress
id: task-client-side-quantity-step-pre-validation-in-cart
title: Client-side quantity step pre-validation in cart
assignee: Arggon
branch: feat/task-client-side-quantity-step-pre-validation-in-cart
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:36:33.921Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-client-side-quantity-step-pre-validation-in-cart
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-client-side-quantity-step-pre-validation-in-cart.md
  Leaves live only under a story. id is the filename stem: task-client-side-quantity-step-pre-validation-in-cart.
  CLI `arggon create task client-side-quantity-step-pre-validation-in-cart` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Client-side quantity step pre-validation in cart

## Context

Follow-up to PR #146's review (task-issue-50): quantities that reach a cart sync without
passing a stepping control (persisted localStorage lines, non-stepper paths) can sit off the
canonical step (`CartItem.QuantityStepFor` — 0.1 kg weight / 1 unit, canonical since the
stepper-snap work, superseding this item's original 0.5 kg note) and the server then rejects
the whole upsert/sale — a wasted round trip for an obviously-correctable value. The server
stays authoritative and its ProblemDetails detail remains the fallback.

## Acceptance

- [x] Entry points diagnosed:
  - Storefront: persisted localStorage lines load any positive quantity as-is (`StorefrontCartState.InitializeAsync`) and are upserted off-step on the next mutation → server 400. `UndoRemoveAsync` restores snapshot quantities as-is; `UpdateQuantity` itself does not snap (the aside's stepper snaps upstream). Stepper-gated add paths (unit/weight modals, default add) are already on-step; conflict merges use server lines (on-step).
  - POS: the cart grid's plain number input commits typed values as-is (HTML `step` does not constrain change events) → `PosCartState.UpdateQuantity` stores an off-step weight → checkout sale rejected by SaleService. Persisted POS carts hydrate unvalidated. Add paths are stepper/1kg/int-only (safe); the stock-cap clamp can still land off-step when the stock snapshot itself is off-step — deliberately left to the server gate.
- [x] Behavior chosen: SNAP (via `CartItem.SnapToStep`, away from zero — the same convention as the quantity stepper) at the sync boundary, not block: avoids a new error UI for trivially-correctable values and matches the established stepper UX; server validation untouched. A quantity that snaps to zero (below half a step) drops the line, mirroring the qty ≤ 0 removal convention and the storefront load filter.
- [x] `StorefrontCartState`: off-step lines (and the pending add delta used by the 409 conflict merge) snap at the top of the sync core, before the upsert; snapped state re-persists.
- [x] `PosCartState`: weight cart-line edits snap before the stock clamp; persisted carts normalize onto the step on load (sub-step lines dropped).
- [x] Tests: off-step persisted storefront line syncs snapped (1.55 → 1.6, payload + local + persisted state), on-step lines sync unchanged, sub-step line dropped with no upsert; POS typed off-step edit snaps, sub-step edit removes, persisted lines normalize/drop on load.
- [x] Specs updated in the same PR: `storefront-cart-quantity-115` (new sync-snap requirement), `pos-stock-validation-081` (step-valid cart-line editing; stale 0.5 kg step references corrected to the canonical 0.1 kg).
- [x] `dotnet build` green; `tests/ArggonStores.Web.Tests` green; `arggon validate` + `arggon spec validate` clean.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #146 (task-issue-50). Segunda sugerencia del ítem, no implementada por scope: pre-validar client-side el step de cantidad (CartItem.QuantityStepFor — múltiplos de 0.5 para weight) antes del sync, para evitar el round-trip de rechazo en el caso obvio. Mantener el server como fuente de verdad y el detalle del server como fallback.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #190: diagnostico honesto de entradas reales - los flujos de modal ya estan gated por stepper; los gaps eran persisted localStorage re-sincronizado tal cual, UndoRemoveAsync, POS typed input (1.55 kg se guardaba verbatim y SaleService rechazaba en checkout) y POS persisted sin validacion. Comportamiento SNAP via SnapToStep (no block, consistente con el stepper de #153); sub-step -> drop (espeja la convencion qty<=0); specs 115 y 081 actualizadas (2 referencias stale de 0.5kg corregidas a 0.1 canonico). 8 tests nuevos; 1246/1246. Nota del body: el 0.5kg era stale desde #153.
