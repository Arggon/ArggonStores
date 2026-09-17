---
type: task
status: in_progress
id: task-evaluate-non-nullable-storeid-on-ecommercecart
title: Evaluate non-nullable StoreId on EcommerceCart
assignee: Arggon
branch: feat/task-evaluate-non-nullable-storeid-on-ecommercecart
parent: story-arggon-adoption
labels: [api, architectural-debt]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:23.484Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-evaluate-non-nullable-storeid-on-ecommercecart
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-evaluate-non-nullable-storeid-on-ecommercecart.md
  Leaves live only under a story. id is the filename stem: task-evaluate-non-nullable-storeid-on-ecommercecart.
  CLI `arggon create task evaluate-non-nullable-storeid-on-ecommercecart` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Evaluate non-nullable StoreId on EcommerceCart

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #136 (task-issue-51). EcommerceCart.StoreId es Guid? y el código termina haciendo !.Value tras checks manuales — nullabilidad recurrente incómoda. Evaluar (con migración si aplica) hacerla non-nullable, o documentar por qué es nullable (carritos sin tienda?). Impacto: entity config, repos y tests.
