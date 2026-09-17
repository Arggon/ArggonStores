---
type: task
status: in_progress
id: task-add-cursor-pointer-affordance-to-remaining-raw-buttons
title: Add cursor-pointer affordance to remaining raw buttons
assignee: Arggon
branch: feat/task-add-cursor-pointer-affordance-to-remaining-raw-buttons
parent: story-arggon-adoption
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:50.099Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-add-cursor-pointer-affordance-to-remaining-raw-buttons
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-add-cursor-pointer-affordance-to-remaining-raw-buttons.md
  Leaves live only under a story. id is the filename stem: task-add-cursor-pointer-affordance-to-remaining-raw-buttons.
  CLI `arggon create task add-cursor-pointer-affordance-to-remaining-raw-buttons` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add cursor-pointer affordance to remaining raw buttons

## Context

PR #173 (task-issue-22) restored `cursor-pointer` per-primitive on Button/PagerNav/QuantityStepper, but ~27 components with raw `<button>`s plus the 3 layouts (PublicLayout, PosLayout, ManagerLayout) still lacked the affordance.

## Acceptance

- [x] Decision recorded: Option A — global base-layer preflight override (over per-component sweep); rationale documented in DESIGN.md §9 Buttons.
- [x] Global rule `button:not(:disabled) { cursor: pointer }` added in `@layer base` of `src/blazor/ArggonStores.Web/Styles/app.css`, covering all raw buttons (the 27 components + 3 layouts) and any future ones.
- [x] Cascade verified: `@layer base` loses to the utilities layer, so explicit `cursor-pointer` (primitives), conditional `cursor-not-allowed` (pseudo-disabled states), and `disabled:cursor-not-allowed` variants still win; disabled buttons don't match `:not(:disabled)` and keep `not-allowed`.
- [x] Regenerated `wwwroot/css/app.css` via `npm run build:css` and committed.
- [x] `dotnet build` green at root; `ArggonStores.Web.Tests` suite green (bUnit markup assertions untouched — verification of the runtime cursor is CSS-level/visual, not testable in bUnit).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #173 (task-issue-22). El fix per-primitive cubre Button/PagerNav/QuantityStepper, pero quedan 27 componentes con botones crudos sin affordance (CheckoutPanel, ProductFormModal, ProductSearch, Cart, Receipt, modals POS/Inventory/Storefront, PendingOrdersSidebar, CustomerAuthGate, StorefrontCartAside/Checkout...) y los 3 layouts (PublicLayout Cerrar sesion x2, PosLayout logout, ManagerLayout). Evaluar: sweep per-primitive manual o un override global de preflight para button:enabled (decidir cual prefiere DESIGN.md).

### 2026-09-17 @Arggon
Origen: review de PR #173 (task-issue-22). El fix per-primitive cubre Button/PagerNav/QuantityStepper, pero quedan 27 componentes con botones crudos sin affordance (CheckoutPanel, ProductFormModal, ProductSearch, Cart, Receipt, modals POS/Inventory/Storefront, PendingOrdersSidebar, CustomerAuthGate, StorefrontCartAside/Checkout) y los 3 layouts (PublicLayout Cerrar sesion x2, PosLayout logout, ManagerLayout). Evaluar: sweep per-primitive manual o override global de preflight para button habilitado (decidir cual prefiere DESIGN.md).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #211: opcion A - override global en @layer base (button:not(:disabled) cursor-pointer), decision alineada al ethos zero-repetition de DESIGN.md y documentada en su seccion de botones; cascada verificada (base pierde contra utilities: los cursor-not-allowed condicionales y disabled: variants de #173 siguen ganando; botones disabled nunca matchean :not(:disabled)); CSS regenerado y diff verificado (solo la regla insertada + un muerto mx-4 legitimo eliminado). Correccion de premisa: Tailwind 4.3.3 preflight NO tiene regla de cursor para button - la flecha default es del UA; el comment de Button.razor de #173 misatribuye la causa (arreglon de una linea, sin archivar). 1299/1299.
