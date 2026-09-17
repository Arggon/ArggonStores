---
type: task
status: in_progress
id: task-intercept-429-in-cart-conflict-retry-path
title: Intercept 429 in cart conflict retry path
assignee: Arggon
branch: feat/task-intercept-429-in-cart-conflict-retry-path
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:34.659Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-intercept-429-in-cart-conflict-retry-path
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-intercept-429-in-cart-conflict-retry-path.md
  Leaves live only under a story. id is the filename stem: task-intercept-429-in-cart-conflict-retry-path.
  CLI `arggon create task intercept-429-in-cart-conflict-retry-path` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Intercept 429 in cart conflict retry path

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #141 (task-issue-45). ResolveConflictWithServerAsync solo captura 409/404: si el retry del conflicto recibe 429, se propaga sin pasar por el gate de rate-limit (que contiene los syncs siguientes, pero no ese retry inmediato). Evaluar interceptar 429 allí también, o documentar por qué no.
