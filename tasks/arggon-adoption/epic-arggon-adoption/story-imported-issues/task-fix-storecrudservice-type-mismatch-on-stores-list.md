---
type: task
status: in_progress
id: task-fix-storecrudservice-type-mismatch-on-stores-list
title: Fix StoreCrudService type mismatch on stores list
assignee: Arggon
branch: feat/task-fix-storecrudservice-type-mismatch-on-stores-list
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:57.394Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-fix-storecrudservice-type-mismatch-on-stores-list
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-fix-storecrudservice-type-mismatch-on-stores-list.md
  Leaves live only under a story. id is the filename stem: task-fix-storecrudservice-type-mismatch-on-stores-list.
  CLI `arggon create task fix-storecrudservice-type-mismatch-on-stores-list` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix StoreCrudService type mismatch on stores list

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #135 (task-issue-71). El admin stores list bindea /api/stores (que devuelve List<StoreSummaryDto>) a List<StoreDto> en StoreCrudService — funciona por tolerancia de forma JSON pero es un type mismatch. Alinear tipos (endpoint dedicado de summary o usar el DTO correcto) + test.
