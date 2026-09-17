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

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #173 (task-issue-22). El fix per-primitive cubre Button/PagerNav/QuantityStepper, pero quedan 27 componentes con botones crudos sin affordance (CheckoutPanel, ProductFormModal, ProductSearch, Cart, Receipt, modals POS/Inventory/Storefront, PendingOrdersSidebar, CustomerAuthGate, StorefrontCartAside/Checkout...) y los 3 layouts (PublicLayout Cerrar sesion x2, PosLayout logout, ManagerLayout). Evaluar: sweep per-primitive manual o un override global de preflight para button:enabled (decidir cual prefiere DESIGN.md).

### 2026-09-17 @Arggon
Origen: review de PR #173 (task-issue-22). El fix per-primitive cubre Button/PagerNav/QuantityStepper, pero quedan 27 componentes con botones crudos sin affordance (CheckoutPanel, ProductFormModal, ProductSearch, Cart, Receipt, modals POS/Inventory/Storefront, PendingOrdersSidebar, CustomerAuthGate, StorefrontCartAside/Checkout) y los 3 layouts (PublicLayout Cerrar sesion x2, PosLayout logout, ManagerLayout). Evaluar: sweep per-primitive manual o override global de preflight para button habilitado (decidir cual prefiere DESIGN.md).
