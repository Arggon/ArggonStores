---
type: task
status: in_progress
id: task-migrate-unitproductmodal-to-quantitystepper
title: Migrate UnitProductModal to QuantityStepper
assignee: Arggon
branch: feat/task-migrate-unitproductmodal-to-quantitystepper
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:22:26.644Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-migrate-unitproductmodal-to-quantitystepper
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-migrate-unitproductmodal-to-quantitystepper.md
  Leaves live only under a story. id is the filename stem: task-migrate-unitproductmodal-to-quantitystepper.
  CLI `arggon create task migrate-unitproductmodal-to-quantitystepper` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate UnitProductModal to QuantityStepper

## Context

Last POS add-item modal still rendering its own raw number `<input>` (+/- buttons), duplicating the shared `QuantityStepper` primitive (finding from PR #153 / PR #180 reviews). WeightEntryModal was migrated in PR #180; this task applies the same precedent to UnitProductModal, preserving select-on-focus (PR #167) and Enter-to-confirm.

## Acceptance

- [x] UnitProductModal delegates quantity entry to the shared `QuantityStepper` (unit mode: `Step = CartItem.UnitQuantityStep` (1), `Min = 1`, `Max` = available stock minus in-cart via `CartQuantityMath`, `InputId = unit-product-quantity`).
- [x] `data-testid`s preserved (`pos-item-modal-confirm` / `pos-item-modal-cancel` via `PosAddItemModalLayout`), confirm payload unchanged (`int` quantity), cancel unchanged.
- [x] Escape still handled only through `KeyboardShortcutService` (priority 100, `canExecute: Show`); no `@onkeydown` Escape on the modal.
- [x] Select-on-focus preserved: `QuantityStepper` now exposes its input's `ElementReference` (`InputElement`), and the modal keeps its `shouldFocus` → `InputSelectInterop.FocusAndSelectAsync` flow targeting the stepper's rendered input (covered by `OnShow_FocusFlow_InvokesSelectInterop`).
- [x] Enter-to-confirm preserved as a primitive capability: `QuantityStepper.OnEnter` fires after the Enter commit; the modal wires it to its confirm handler.
- [x] Over-stock inline error is defensive-only (stepper clamps typed/button values at Max), mirroring WeightEntryModal; `stepperMax` floors at 1 so `Math.Clamp` never gets min > max when out of stock (same pattern as `StorefrontWeightModal.StepperMax`).
- [x] `UnitProductModalTest` reworked for stepper semantics (clamp at stock, defensive error via reflection, Enter-to-confirm, decrement no-op at 1, formatted display) — 13 tests green.
- [x] Spec updated in-PR: `docs/specs/spec-pos-stock-validation-081.md` (unit modal clamps at commit; inline error is defensive-only), mirroring the PR #180 weight-modal wording.
- [x] `dotnet build` clean at root; `dotnet test tests/ArggonStores.Web.Tests` all green.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #180 (task-migrate-weightentrymodal-to-quantitystepper). UnitProductModal sigue con input crudo (la otra duplicacion señalada por #153). Migrarlo a QuantityStepper + considerar en el primitivo: exponer el input ref (autofocus al abrir) y opcion Enter-para-confirmar-directo si el flujo POS lo necesita - ambas se perdieron en la migracion del modal de peso y son features del primitivo, no del modal.
