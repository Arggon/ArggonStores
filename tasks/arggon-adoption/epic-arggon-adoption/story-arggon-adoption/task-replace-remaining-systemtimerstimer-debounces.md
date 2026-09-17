---
type: task
status: in_progress
id: task-replace-remaining-systemtimerstimer-debounces
title: Replace remaining System.Timers.Timer debounces
assignee: Arggon
branch: feat/task-replace-remaining-systemtimerstimer-debounces
parent: story-arggon-adoption
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:16.533Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-replace-remaining-systemtimerstimer-debounces
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-replace-remaining-systemtimerstimer-debounces.md
  Leaves live only under a story. id is the filename stem: task-replace-remaining-systemtimerstimer-debounces.
  CLI `arggon create task replace-remaining-systemtimerstimer-debounces` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Replace remaining System.Timers.Timer debounces

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #140 (task-issue-56). El patrón nuevo (Task.Delay + TimeProvider + CTS linkeado a disposal, testeable con FakeTimeProvider) quedó aplicado en Storefront; SalesHistory.razor e Inventory.razor siguen con System.Timers.Timer de 500ms para sus búsquedas. Portar con los mismos tests deterministas.
