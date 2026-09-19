---
type: task
status: in_progress
id: task-track-and-gitignore-the-lscache-language-cache
title: Track and gitignore the lscache language cache
assignee: Arggon
branch: feat/task-track-and-gitignore-the-lscache-language-cache
parent: story-arggon-adoption
labels: [cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:42.211Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-track-and-gitignore-the-lscache-language-cache
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-track-and-gitignore-the-lscache-language-cache.md
  Leaves live only under a story. id is the filename stem: task-track-and-gitignore-the-lscache-language-cache.
  CLI `arggon create task track-and-gitignore-the-lscache-language-cache` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Track and gitignore the lscache language cache

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #198 (task-issue-24). src/blazor/ArggonStores.Web/ArggonStores.Web.csproj.lscache (cache del language service de C# Dev Kit) esta trackeada en git. Agregar a .gitignore y git rm --cached. Menor.
