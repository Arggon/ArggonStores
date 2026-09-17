---
type: task
status: in_progress
id: task-apply-reactive-session-restoration-pattern-to-myprofile
title: Apply reactive session-restoration pattern to MyProfile
assignee: Arggon
branch: feat/task-apply-reactive-session-restoration-pattern-to-myprofile
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:52.795Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-apply-reactive-session-restoration-pattern-to-myprofile
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-apply-reactive-session-restoration-pattern-to-myprofile.md
  Leaves live only under a story. id is the filename stem: task-apply-reactive-session-restoration-pattern-to-myprofile.
  CLI `arggon create task apply-reactive-session-restoration-pattern-to-myprofile` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Apply reactive session-restoration pattern to MyProfile

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: review del coordinator de PR #110 (bug-issue-59). MyProfile.razor tiene el mismo gate de inicialización (return temprano si !IsAuthenticated antes de cargar direcciones/prefill). El fix del gate reactivo en CustomerAuthGate mitiga gran parte del síntoma (la página ahora monta solo autenticado), pero la página carece de la guardia reactiva OnChange si algún path futuro la monta antes de la restauración. Aplicar el mismo patrón MyOrders (suscripción + guardia de carga única). Nota para la spec customer-session-044: InitializeAsync setea _initialized=true ANTES del await, así que dos bootstrappers concurrentes (header + gate) pueden early-return mientras la restauración sigue en curso — es lo que hace alcanzable el race en producción.
