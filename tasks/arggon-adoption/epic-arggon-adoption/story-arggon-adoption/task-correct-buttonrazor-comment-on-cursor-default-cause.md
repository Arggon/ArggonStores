---
type: task
status: in_progress
id: task-correct-buttonrazor-comment-on-cursor-default-cause
title: Correct Button.razor comment on cursor default cause
assignee: Arggon
branch: feat/task-correct-buttonrazor-comment-on-cursor-default-cause
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:31.825Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-correct-buttonrazor-comment-on-cursor-default-cause
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-correct-buttonrazor-comment-on-cursor-default-cause.md
  Leaves live only under a story. id is the filename stem: task-correct-buttonrazor-comment-on-cursor-default-cause.
  CLI `arggon create task correct-buttonrazor-comment-on-cursor-default-cause` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Correct Button.razor comment on cursor default cause

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #211 (task-add-cursor-pointer). El comment de Button.razor (de #173) atribuye el cursor default al preflight de Tailwind - en tailwindcss 4.3.3 el preflight NO tiene regla de cursor para button (la flecha default es del UA del browser). Corregir el comment (una linea); el fix en si sigue correcto.
