---
type: task
status: in_progress
id: task-back-off-client-cart-delete-on-429
title: Back off client cart delete on 429
assignee: Arggon
branch: feat/task-back-off-client-cart-delete-on-429
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:48:35.074Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-back-off-client-cart-delete-on-429
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-back-off-client-cart-delete-on-429.md
  Leaves live only under a story. id is the filename stem: task-back-off-client-cart-delete-on-429.
  CLI `arggon create task back-off-client-cart-delete-on-429` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Back off client cart delete on 429

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #131 (task-issue-30). Tras el CartPolicy en DELETE, el cliente reintenta el delete en el próximo sync (una vez por sync, event-driven). Hoy es seguro (presupuesto 60/15min vs 1 delete/sync), pero un backoff explícito al 429 (honrando Retry-After, que ApiException ya expone desde #112) sería más limpio. Evaluar junto con task-issue-45 (Retry-After del CartPolicy).
