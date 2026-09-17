---
type: task
status: in_progress
id: task-client-side-quantity-step-pre-validation-in-cart
title: Client-side quantity step pre-validation in cart
assignee: Arggon
branch: feat/task-client-side-quantity-step-pre-validation-in-cart
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:36:33.921Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-client-side-quantity-step-pre-validation-in-cart
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-client-side-quantity-step-pre-validation-in-cart.md
  Leaves live only under a story. id is the filename stem: task-client-side-quantity-step-pre-validation-in-cart.
  CLI `arggon create task client-side-quantity-step-pre-validation-in-cart` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Client-side quantity step pre-validation in cart

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #146 (task-issue-50). Segunda sugerencia del ítem, no implementada por scope: pre-validar client-side el step de cantidad (CartItem.QuantityStepFor — múltiplos de 0.5 para weight) antes del sync, para evitar el round-trip de rechazo en el caso obvio. Mantener el server como fuente de verdad y el detalle del server como fallback.
