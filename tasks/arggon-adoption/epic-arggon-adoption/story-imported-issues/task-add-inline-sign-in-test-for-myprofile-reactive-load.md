---
type: task
status: in_progress
id: task-add-inline-sign-in-test-for-myprofile-reactive-load
title: Add inline sign-in test for MyProfile reactive load
assignee: Arggon
branch: feat/task-add-inline-sign-in-test-for-myprofile-reactive-load
parent: story-imported-issues
labels: [tests]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:25:18.158Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-add-inline-sign-in-test-for-myprofile-reactive-load
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-add-inline-sign-in-test-for-myprofile-reactive-load.md
  Leaves live only under a story. id is the filename stem: task-add-inline-sign-in-test-for-myprofile-reactive-load.
  CLI `arggon create task add-inline-sign-in-test-for-myprofile-reactive-load` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add inline sign-in test for MyProfile reactive load

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #213 (task-apply-reactive-session-restoration-pattern-to-myprofile). El fix arregla ademas el camino de sign-in INLINE (perfil ya inicializado + sesion establecida por el gate: prefill/direcciones nunca cargaban antes). Los 4 tests nuevos cubren late-restoration y SPA; agregar el caso especifico inline sign-in -> carga unica de datos.
