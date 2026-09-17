---
type: task
status: in_progress
id: task-unify-weight-quantity-step-client-vs-server
title: Unify weight quantity step client vs server
assignee: Arggon
branch: feat/task-unify-weight-quantity-step-client-vs-server
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:40.922Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-unify-weight-quantity-step-client-vs-server
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-unify-weight-quantity-step-client-vs-server.md
  Leaves live only under a story. id is the filename stem: task-unify-weight-quantity-step-client-vs-server.
  CLI `arggon create task unify-weight-quantity-step-client-vs-server` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unify weight quantity step client vs server

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W04 (PR #91). Divergencia menor documentada en `spec-server-cart-unit-type-095`: el cliente entra peso en pasos de 0.1 (`CartItem.QuantityStepFor`) pero `CartService` acepta cualquier peso de ≤2 decimales (0.05, 1.75...). Decidir si el server debe validar el step o es tolerancia intencional; la spec registra el comportamiento implementado.
