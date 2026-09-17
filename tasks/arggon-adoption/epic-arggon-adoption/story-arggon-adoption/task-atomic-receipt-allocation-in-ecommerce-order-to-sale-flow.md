---
type: task
status: in_progress
id: task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow
title: Atomic receipt allocation in ecommerce order-to-sale flow
assignee: Arggon
branch: feat/task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:10.889Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow.md
  Leaves live only under a story. id is the filename stem: task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow.
  CLI `arggon create task atomic-receipt-allocation-in-ecommerce-order-to-sale-flow` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Atomic receipt allocation in ecommerce order-to-sale flow

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #117 (bug-receipt-collision-race-surfaces-as-unhandled-500). CreateSaleFromOrderAsync (ecommerce order → sale) asigna número de recibo de forma NO transaccional; el fix de #117 cubrió solo el camino POS (SaleService). Si dos órdenes de la misma tienda se convierten concurrentemente, aplica la misma carrera de unique index. Evaluar mismo patrón de reintento + 409, o resolución atómica (secuencia por tienda) si se decide para ambos caminos.
