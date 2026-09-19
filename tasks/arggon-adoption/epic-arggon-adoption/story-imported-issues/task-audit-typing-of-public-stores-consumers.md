---
type: task
status: in_progress
id: task-audit-typing-of-public-stores-consumers
title: Audit typing of public stores consumers
assignee: Arggon
branch: feat/task-audit-typing-of-public-stores-consumers
parent: story-imported-issues
labels: [blazor]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:25:23.431Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-audit-typing-of-public-stores-consumers
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-audit-typing-of-public-stores-consumers.md
  Leaves live only under a story. id is the filename stem: task-audit-typing-of-public-stores-consumers.
  CLI `arggon create task audit-typing-of-public-stores-consumers` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Audit typing of public stores consumers

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #210 (task-fix-storecrudservice-type-mismatch). Mismo patron de type mismatch a auditar: /api/public/stores devuelve List<StoreSummaryDto> y los clientes Blazor (StorefrontService/marketplace) podrian estar bindeando List<StoreDto> o shapes distintas. Verificar y alinear tipos como en #210.
