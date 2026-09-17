---
type: task
status: in_progress
id: task-add-already-in-cart-hint-on-product-detail-page
title: Add already-in-cart hint on product detail page
assignee: Arggon
branch: feat/task-add-already-in-cart-hint-on-product-detail-page
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:22.243Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-add-already-in-cart-hint-on-product-detail-page
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-add-already-in-cart-hint-on-product-detail-page.md
  Leaves live only under a story. id is the filename stem: task-add-already-in-cart-hint-on-product-detail-page.
  CLI `arggon create task add-already-in-cart-hint-on-product-detail-page` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add already-in-cart hint on product detail page

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #142 (task-issue-20). Si todo el stock disponible ya está en el carrito, el stepper del detalle llega a 0 y el botón Agregar se deshabilita sin explicación. Agregar hint (Ya está en tu carrito o similar) cuando quantity > MaxQuantity por esa causa.
