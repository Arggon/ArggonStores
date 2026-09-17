---
type: task
status: in_progress
id: task-de-static-localstorage-module-cache-for-test-isolation
title: De-static LocalStorage module cache for test isolation
assignee: Arggon
branch: feat/task-de-static-localstorage-module-cache-for-test-isolation
parent: story-arggon-adoption
labels: [tests, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:01.981Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-de-static-localstorage-module-cache-for-test-isolation
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-de-static-localstorage-module-cache-for-test-isolation.md
  Leaves live only under a story. id is the filename stem: task-de-static-localstorage-module-cache-for-test-isolation.
  CLI `arggon create task de-static-localstorage-module-cache-for-test-isolation` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# De-static LocalStorage module cache for test isolation

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #162 (task-sweep-stale-guest-order-tokens). Services/LocalStorage.cs tiene static IJSObjectReference _module que FILTRA entre tests bUnit - sospecha fuerte de ser la causa raiz de la familia de flakes order-dependientes (CartStateTest/StorefrontCartStateTest comparten modulo; la sweep de #162 evito el cache haciendo su propio import dinamico justamente por eso). Refactorizar a cache por-provider o inyectable, y validar contra la familia de flakes (task-issue-26).
