---
type: task
status: in_progress
id: task-guardedonchange-for-cartstatebase-and-authstate-refresh
title: GuardedOnChange for CartStateBase and AuthState refresh
assignee: Arggon
branch: feat/task-guardedonchange-for-cartstatebase-and-authstate-refresh
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:31:00.565Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-guardedonchange-for-cartstatebase-and-authstate-refresh
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-guardedonchange-for-cartstatebase-and-authstate-refresh.md
  Leaves live only under a story. id is the filename stem: task-guardedonchange-for-cartstatebase-and-authstate-refresh.
  CLI `arggon create task guardedonchange-for-cartstatebase-and-authstate-refresh` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# GuardedOnChange for CartStateBase and AuthState refresh

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: review del coordinator de PR #102 (bug-unguarded-onchange-invocations-break-co-subscribers). GuardedOnChange aísla por suscriptor (GetInvocationList + try/catch por handler); CartStateBase en cambio envuelve el OnChange?.Invoke() completo en un solo try/catch, así que un suscriptor temprano que lanza sigue bloqueando a los demás. Migrar CartStateBase.NotifyStateChanged al helper (mejora pura, cuidado con la superficie de verificación de spec-state-container-error-isolation-105) y cubrir AuthState.OnRefreshNeeded que quedó sin guardar.
