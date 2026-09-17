---
type: task
status: in_progress
id: task-align-weight-quantities-to-two-decimals
title: Align weight quantities to two decimals
assignee: Arggon
branch: feat/task-align-weight-quantities-to-two-decimals
parent: story-arggon-adoption
labels: [blazor, api, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:04.068Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-align-weight-quantities-to-two-decimals
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-align-weight-quantities-to-two-decimals.md
  Leaves live only under a story. id is the filename stem: task-align-weight-quantities-to-two-decimals.
  CLI `arggon create task align-weight-quantities-to-two-decimals` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Align weight quantities to two decimals

## Context

Product decision (2026-09-17): the canonical weight rule changes from "multiples of 0.1 kg"
(set by task-unify-weight-quantity-step-client-vs-server / PR #153) to "up to two decimal
places" — stock reception already accepts 2 decimals and product confirmed that is correct;
cart, sale and UI align to the same rule. This partially reverts #153's step-multiple
validation (back to the <=2-decimals rule CartService had before #153) while keeping #153's
other contributions: the shared constant location in `ArggonStores.Shared`, the
snap-on-entry concept (now snapping onto the 0.01 kg grid), and the spec structure.
Closes task-unify-receiptservice-weight-decimals-with-sale-step (reception already 2-decimal;
sale/cart now agree).

## Acceptance

- [x] Shared: `CartItem.WeightQuantityStep`/`IsOnStep`/`SnapToStep`/`QuantityStepFor` replaced by
      `MaxWeightDecimalPlaces = 2`, `MinWeightQuantity = 0.01`, `QuantityGridFor`,
      `IsWithinDecimalPlaces`, `SnapToGrid` (unit type keeps `UnitQuantityStep = 1`).
- [x] CartService: weight validation is at-most-2-decimals (exact decimal arithmetic), error copy
      restored to the pre-#153 wording ("at most 2 decimal places for weight products").
- [x] SaleService: same 2-decimal rule replaces the step-multiple check.
- [x] QuantityStepper: typed input snaps to the canonical 0.01 grid (1.555 commits as 1.56;
      1.75 commits as typed); 0.5/0.1 quick/button increments kept as convenience.
- [x] StorefrontCartState `SnapOffStepQuantitiesForSync` (renamed `SnapOffGridQuantitiesForSync`)
      and PosCartState persisted-normalization snap onto the 0.01 grid; 1.55 is valid and stays.
- [x] Tests updated across both suites: shared grid math, CartService, SaleService,
      SalesController comment, QuantityStepper, WeightEntryModal, StorefrontCartEditing,
      StorefrontCartState (1.55 stays, 1.555 snaps, 0.004 drops), CartStateTest (POS), 
      StorefrontWeightModal/StorefrontCartAddFeedback references.
- [x] Specs aligned: server-cart-unit-type-095, storefront-cart-quantity-115,
      pos-stock-validation-081, weight-entry-input-138 (plus truthful touches on
      storefront-weight-entry-127 and pos-add-item-modal-072 default-grid wording).
      `arggon spec validate` clean.
- [x] `dotnet build` green at root; both test suites green.

## Notes

### 2026-09-17 @Arggon
DECISION DE PRODUCTO (2026-09-17): el paso canonico de peso pasa de 0.1 (fijado en #153) a HASTA DOS DECIMALES - la recepcion de stock acepta 2 decimales y es correcto; carrito, venta y UI se alinean a la misma regla. Alcance: (1) Shared: reemplazar WeightQuantityStep/IsOnStep/SnapToStep por MaxWeightDecimalPlaces=2 + validacion de hasta-2-decimales; (2) CartService: la validacion de multiplo-de-step vuelve a la regla de <=2 decimales; (3) SaleService: idem (hoy valida multiplo); (4) QuantityStepper: snap a 0.01 (botones rapidos 0.5 se mantienen como conveniencia); (5) SnapOffStepQuantitiesForSync de #190 pasa a la grilla de 2 decimales (1.55 pasa a ser valido); (6) Tests: actualizar los que pinnearon 1.55->1.6 y boundaries; (7) Specs: 095, 115, 081, 138 alineadas; cierra task-unify-receiptservice-weight-decimals-with-sale-step (recepcion ya cumple).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #203: alineacion completa a 2 decimales en todas las capas - Shared (MaxWeightDecimalPlaces=2, QuantityGridFor/IsWithinDecimalPlaces/SnapToGrid, rename honesto del concepto step), CartService vuelve a la regla <=2 decimales con el copy pre-#153, SaleService alineado, stepper snapea a 0.01 (botones rapidos 0.5 como conveniencia), SnapOffGrid + normalizacion POS en la grilla (1.55 VALIDO y queda), specs 095/115/081/138 + 127 y 072 alineadas. 1064 Api + 1274 Web verdes. Cierra el lado validacion de task-unify-receiptservice (coordinator la flipa). Nota para producto: el default de apertura de peso cambio 0.1->0.01 (unidad minima vendible); si se quiere preset mas amigable (0.1/0.5) es un tweak de una linea. Smoke de peso POS+storefront delegado al coordinator.
