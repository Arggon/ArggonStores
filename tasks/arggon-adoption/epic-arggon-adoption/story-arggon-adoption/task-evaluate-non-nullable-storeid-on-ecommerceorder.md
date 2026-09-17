---
type: task
status: in_progress
id: task-evaluate-non-nullable-storeid-on-ecommerceorder
title: Evaluate non-nullable StoreId on EcommerceOrder
assignee: Arggon
branch: feat/task-evaluate-non-nullable-storeid-on-ecommerceorder
parent: story-arggon-adoption
labels: [api, architectural-debt]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:37.077Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-evaluate-non-nullable-storeid-on-ecommerceorder
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-evaluate-non-nullable-storeid-on-ecommerceorder.md
  Leaves live only under a story. id is the filename stem: task-evaluate-non-nullable-storeid-on-ecommerceorder.
  CLI `arggon create task evaluate-non-nullable-storeid-on-ecommerceorder` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Evaluate non-nullable StoreId on EcommerceOrder

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: handoff de PR #201 (task-evaluate-non-nullable-storeid-on-ecommercecart). EcommerceOrder.StoreId es nullable con el mismo smell (!.Value en OrderService). Mismo analisis: rutas de creacion, posibilidad historica de nulls, migracion si aplica. El cart hermano quedo non-nullable con la migracion MakeEcommerceCartStoreIdRequired (PR #201).
