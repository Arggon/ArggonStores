---
type: task
status: in_progress
id: task-fix-unit-line-quantity-decimal-format-in-cart-lines
title: Fix unit-line quantity decimal format in cart lines
assignee: Arggon
branch: feat/task-fix-unit-line-quantity-decimal-format-in-cart-lines
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:22:18.910Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-fix-unit-line-quantity-decimal-format-in-cart-lines
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-fix-unit-line-quantity-decimal-format-in-cart-lines.md
  Leaves live only under a story. id is the filename stem: task-fix-unit-line-quantity-decimal-format-in-cart-lines.
  CLI `arggon create task fix-unit-line-quantity-decimal-format-in-cart-lines` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix unit-line quantity decimal format in cart lines

## Context

Post-#204 E2E smoke found the #203 two-decimal alignment leaked into unit cart
lines: the QuantityStepper rendered every quantity with the weight-style decimal
format, so a unit line showed "1.0 und" instead of "1 und". Weight lines ("1.37
kg") were correct.

## Acceptance

- [x] QuantityStepper display format respects UnitType: unit quantities render as whole numbers ("1", "2"), never with a forced decimal ("1.0 und")
- [x] Weight quantities keep the decimal display ("1.37", "1.0 kg" convention unchanged)
- [x] Fix applied at the shared component (QuantityStepper) and wired at every quantity display site on the cart surface: StorefrontCartLines stepper; other stepper callers (StorefrontWeightModal, POS WeightEntryModal, Marketplace ProductDetail) pass UnitType explicitly
- [x] Regression tests: unit line renders "2" not "2.0" and weight line renders "1.37" (StorefrontCartEditingTest); unit/weight display-format unit cases (QuantityStepperTest)
- [x] `dotnet build` (root slnx) green; `dotnet test tests/ArggonStores.Web.Tests` green (1316/1317 first run, the 1 failure an unrelated known-flaky debounce timing test that passes 14/14 in isolation)

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E post-fix de PR #204. Tras la alineacion a 2 decimales (#203), la linea unitaria del carrito renderiza la cantidad como 1.0 (formato de 2 decimales aplicado a productos por unidad). Deberia mostrar 1 (entero) para unit y 1.37 para weight. Migrar el formato al helper que ya distingue UnitType (QuantityStepFor/GetUnitLabel family).

### 2026-09-17 @Arggon
Root cause: QuantityStepper.Format used a fixed 0.0## decimal format for every line; the #203 two-decimal alignment only changed cart data, the stepper display was always decimal-forced. Fix: new UnitType parameter on QuantityStepper mirrors CartItem.QuantityGridFor semantics (Weight = decimal '1.37'/'1.0 kg' unchanged; Unit/'Volume'/other = whole numbers '1'; null = legacy decimal so existing defaults behave as before). Wired at all 4 call sites: StorefrontCartLines (item.UnitType), StorefrontWeightModal (Product.UnitType), POS WeightEntryModal (UnitTypeWeight), Marketplace ProductDetail (product.UnitType). Weight trailing-zero convention kept per existing pinned expectations (QuantityStepperTest '5.0'/'0.0', WeightEntryModalTest): '1.5' shows as '1.5', integer kg as '1.0'. Tests: QuantityStepperTest +3 display-format cases, StorefrontCartEditingTest +2 regression cases (unit '2' not '2.0'; weight '1.37' unchanged). Suite 1316/1317; the 1 failure was SalesHistoryPageTest debounce timing flake, passes 14/14 isolated.

### handoff 2026-09-17 @Arggon — next: Coordinator review + smoke-gate drive (storefront cart with one unit + one weight line: steppers must show '2 und' / '1.37 kg'); PR is draft against dev, do not merge before verdict.
- branch: feat/task-fix-unit-line-quantity-decimal-format-in-cart-lines

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #217: causa raiz en el punto unico - QuantityStepper formateaba todo con 0.0##; nuevo param UnitType con formato por tipo (weight 0.0## intacto, unit entero 0 con AwayFromZero, null legacy); superficies actualizadas (CartLines, WeightEntryModal, ProductDetail, StorefrontWeightModal); aside/recap no muestran cantidades por linea (verificado). Tests: 3 del primitivo + 2 de regresion en lines. Nota: el helper FormatQuantity se descarto con justificacion (apendia kg y su formato rompia el 1.0 kg pineado). 1316/1317 (flake conocido). Smoke gate pendiente en el re-smoke general.
