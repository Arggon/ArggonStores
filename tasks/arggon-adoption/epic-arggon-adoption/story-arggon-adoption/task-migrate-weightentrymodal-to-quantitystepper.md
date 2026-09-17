---
type: task
status: in_progress
id: task-migrate-weightentrymodal-to-quantitystepper
title: Migrate WeightEntryModal to QuantityStepper
assignee: Arggon
branch: feat/task-migrate-weightentrymodal-to-quantitystepper
parent: story-arggon-adoption
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:12.566Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-migrate-weightentrymodal-to-quantitystepper
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-migrate-weightentrymodal-to-quantitystepper.md
  Leaves live only under a story. id is the filename stem: task-migrate-weightentrymodal-to-quantitystepper.
  CLI `arggon create task migrate-weightentrymodal-to-quantitystepper` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate WeightEntryModal to QuantityStepper

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] WeightEntryModal renders the shared QuantityStepper (weight mode: `CartItem.WeightQuantityStep` 0.1 kg step, Max = available stock) instead of a raw number input
- [x] Confirm/cancel semantics and `pos-item-modal-confirm`/`pos-item-modal-cancel` test ids unchanged; Escape cancel via `KeyboardShortcutService` preserved
- [x] Confirm payload goes through the stepper: snapped to the 0.1 kg step, clamped at available stock
- [x] WeightEntryModalTest updated: stepper rendering, snap/clamp behavior, raw-text preservation while editing, unchanged confirm payload (15 tests green)
- [x] Specs updated in the same PR: `weight-entry-input-138` (stepper commit semantics), `pos-stock-validation-081` (stock clamp replaces the inline over-stock error path)
- [x] `dotnet build` (root slnx) clean; `dotnet test tests/ArggonStores.Web.Tests` all green (1069 passed, 0 failed); `arggon validate` ok

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #153. WeightEntryModal sigue renderizando un input crudo para peso (duplicación del patrón; ya alineado a la constante del step tras #153). Migrarlo a QuantityStepper para unificar UX y evitar divergencias futuras.

### 2026-09-17 @Arggon
Migration done on feat/task-migrate-weightentrymodal-to-quantitystepper. Behavior deltas to be aware of at review: (1) Enter inside the weight input now COMMITS the typed value (shared stepper contract, same as StorefrontWeightModal/ProductDetail) instead of directly adding to cart — the Agregar al Carrito button remains the only confirm. (2) Autofocus of the input on modal open was dropped: QuantityStepper does not expose its internal input ref; +/- buttons and click-to-focus remain. If POS keyboard flow needs autofocus or Enter-to-add, file a follow-up to add an autofocus/Enter option to the QuantityStepper primitive (out of scope here — primitive may be owned by another wave). (3) The client-only 100 kg cap ('El peso no puede exceder 100.') was removed: not enforced server-side, not in any spec, and incoherent with the stepper clamp (it previously showed the error while the add button stayed enabled). Max is now the available stock, clamped by the stepper; over-stock inline error is defensive-only (mirrors StorefrontWeightModal + its reflection test). Specs weight-entry-input-138 and pos-stock-validation-081 updated in the same PR. Evidence: Web.Tests 1069 passed / 0 failed (15 in WeightEntryModalTest), spec validate clean.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #180: raw input reemplazado por QuantityStepper (step canonico 0.1, max = stock disponible via CartQuantityMath, testids intactos); specs 138 y 081 actualizadas in-PR. Cambios de comportamiento aceptados y documentados: Enter ahora confirma (no agrega - nunca estuvo spec'd), autofocus de apertura perdido (el stepper no expone el input ref), cap client de 100kg removido (nunca server-side, incoherente con el clamp). 1069/1069. Follow-up archivado: UnitProductModal sigue con input crudo - mismo tratamiento + feature de autofocus/Enter en el primitivo.
