---
type: task
status: in_progress
id: task-keybinding-registry-expand-usage-observe-handler-faults
title: "Keybinding registry: expand usage, observe handler faults"
assignee: Arggon
branch: feat/task-keybinding-registry-expand-usage-observe-handler-faults
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:33:27.373Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-keybinding-registry-expand-usage-observe-handler-faults
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-keybinding-registry-expand-usage-observe-handler-faults.md
  Leaves live only under a story. id is the filename stem: task-keybinding-registry-expand-usage-observe-handler-faults.
  CLI `arggon create task keybinding-registry-expand-usage-observe-handler-faults` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Keybinding registry: expand usage, observe handler faults

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (PR #97). `spec-keybinding-registry-059`: solo Escape pasa por el registry; `DispatchAsync` ejecuta handlers fire-and-forget (excepciones de handler no observadas). Evaluar migrar los demás atajos al registry y envolver el dispatch con logging/aislamiento. Relacionado: `spec-keyboard-navigation-060` (prioridades, checkout 100).
