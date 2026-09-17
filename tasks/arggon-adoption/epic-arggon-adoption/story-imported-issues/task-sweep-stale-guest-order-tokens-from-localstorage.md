---
type: task
status: in_progress
id: task-sweep-stale-guest-order-tokens-from-localstorage
title: Sweep stale guest order tokens from localStorage
assignee: Arggon
branch: feat/task-sweep-stale-guest-order-tokens-from-localstorage
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:16.452Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-sweep-stale-guest-order-tokens-from-localstorage
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-sweep-stale-guest-order-tokens-from-localstorage.md
  Leaves live only under a story. id is the filename stem: task-sweep-stale-guest-order-tokens-from-localstorage.
  CLI `arggon create task sweep-stale-guest-order-tokens-from-localstorage` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Sweep stale guest order tokens from localStorage

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #123 (task-issue-64). La remoción en consumo cubre tokens de órdenes cuyo retorno se visita; los tokens de órdenes nunca confirmadas (pago abandonado en Pending) persisten indefinidamente. Propuesta: envelope {token, createdAt} en localStorage + sweep al boot del storefront o en HandleOrderCreated (requiere nuevo interop de enumeración en wwwroot/js/storage.js y manejar el formato plano legacy).
