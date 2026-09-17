---
type: task
status: in_progress
id: task-remove-dead-handlesearch-handlers-in-manager-pages
title: Remove dead HandleSearch handlers in manager pages
assignee: Arggon
branch: feat/task-remove-dead-handlesearch-handlers-in-manager-pages
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:16.625Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-remove-dead-handlesearch-handlers-in-manager-pages
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-remove-dead-handlesearch-handlers-in-manager-pages.md
  Leaves live only under a story. id is the filename stem: task-remove-dead-handlesearch-handlers-in-manager-pages.
  CLI `arggon create task remove-dead-handlesearch-handlers-in-manager-pages` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Remove dead HandleSearch handlers in manager pages

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #159 (task-replace-remaining-systemtimerstimer-debounces). HandleSearch(KeyboardEventArgs) en Inventory.razor.cs y SalesHistory.razor.cs no esta bindeado en el markup (solo bind:after HandleSearchInput) - dead code portado por scope. Evaluar eliminacion (verificar que ningun otro caller exista).
