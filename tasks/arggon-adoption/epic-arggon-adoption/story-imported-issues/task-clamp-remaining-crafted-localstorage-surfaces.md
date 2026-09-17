---
type: task
status: in_progress
id: task-clamp-remaining-crafted-localstorage-surfaces
title: Clamp remaining crafted-localStorage surfaces
assignee: Arggon
branch: feat/task-clamp-remaining-crafted-localstorage-surfaces
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:05:37.045Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-clamp-remaining-crafted-localstorage-surfaces
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-clamp-remaining-crafted-localstorage-surfaces.md
  Leaves live only under a story. id is the filename stem: task-clamp-remaining-crafted-localstorage-surfaces.
  CLI `arggon create task clamp-remaining-crafted-localstorage-surfaces` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Clamp remaining crafted-localStorage surfaces

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #172 (bug-issue-48). Quedan 2 superficies de la misma clase crafted-localStorage: (1) PosCartState.GetStockCap (src/blazor/ArggonStores.Web/Services/PosCartState.cs:231) tiene (int)Math.Floor(item.Stock) sin guardar - no crashea pero produce un cap de UI basura para Stock craftado; (2) las sumas de dinero de StorefrontCartState (UnitPrice * Quantity sobre lineas craftadas) pueden OverflowException. Aplicar el patron de saturacion de CartQuantityMath.SumFor.
