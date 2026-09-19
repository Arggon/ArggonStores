---
type: task
status: in_progress
id: task-pin-or-upgrade-global-dotnet-ef-tool-version
title: Pin or upgrade global dotnet-ef tool version
assignee: Arggon
branch: feat/task-pin-or-upgrade-global-dotnet-ef-tool-version
parent: story-arggon-adoption
labels: [infrastructure]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:39.770Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-pin-or-upgrade-global-dotnet-ef-tool-version
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-pin-or-upgrade-global-dotnet-ef-tool-version.md
  Leaves live only under a story. id is the filename stem: task-pin-or-upgrade-global-dotnet-ef-tool-version.
  CLI `arggon create task pin-or-upgrade-global-dotnet-ef-tool-version` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Pin or upgrade global dotnet-ef tool version

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #214 (task-evaluate-non-nullable-storeid). El dotnet ef global (10.0.8) es mas viejo que el SDK runtime (10.0.11) - warning en cada invocacion. Pinneear/actualizar la herramienta global y documentar la version esperada en AGENTS.md (que ya documenta que ef requiere instalacion global).
