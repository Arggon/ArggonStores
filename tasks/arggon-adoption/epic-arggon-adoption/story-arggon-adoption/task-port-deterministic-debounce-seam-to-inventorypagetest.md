---
type: task
status: in_progress
id: task-port-deterministic-debounce-seam-to-inventorypagetest
title: Port deterministic debounce seam to InventoryPageTest
assignee: Arggon
branch: feat/task-port-deterministic-debounce-seam-to-inventorypagetest
parent: story-arggon-adoption
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:22:05.318Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-port-deterministic-debounce-seam-to-inventorypagetest
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-port-deterministic-debounce-seam-to-inventorypagetest.md
  Leaves live only under a story. id is the filename stem: task-port-deterministic-debounce-seam-to-inventorypagetest.
  CLI `arggon create task port-deterministic-debounce-seam-to-inventorypagetest` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Port deterministic debounce seam to InventoryPageTest

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #187 (task-issue-10). InventoryPageTest.DebouncedSearch_RapidKeystrokes usa polling de wall-clock (WaitUntil.WaitUntilAsync, 5s) en vez del seam determinista SearchDebounceTaskForTests que #158ponce en Storefront - flaqueo 1 vez aislado y 1 en suite, y paso en ambas. Portar el seam (o el patron await-el-task) al test de Inventory; ya existe precedenta completa.
