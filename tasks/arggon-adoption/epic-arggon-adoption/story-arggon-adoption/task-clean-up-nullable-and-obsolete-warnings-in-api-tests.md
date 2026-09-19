---
type: task
status: in_progress
id: task-clean-up-nullable-and-obsolete-warnings-in-api-tests
title: Clean up nullable and obsolete warnings in Api tests
assignee: Arggon
branch: feat/task-clean-up-nullable-and-obsolete-warnings-in-api-tests
parent: story-arggon-adoption
labels: [tests, cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T17:03:28.379Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-clean-up-nullable-and-obsolete-warnings-in-api-tests
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-clean-up-nullable-and-obsolete-warnings-in-api-tests.md
  Leaves live only under a story. id is the filename stem: task-clean-up-nullable-and-obsolete-warnings-in-api-tests.
  CLI `arggon create task clean-up-nullable-and-obsolete-warnings-in-api-tests` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Clean up nullable and obsolete warnings in Api tests

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: hallazgo de PR #130. Warnings preexistentes CS8618/CS0618 (y similares) en OrderServiceTests, CustomerAccountServiceUnitTests, SaleServiceReceiptNumberUnitTests, StoreMercadoPagoResolverTests y otros de Api.Tests. Limpieza para que build -warnaslevel limpio sea viable; tocar solo tests, sin cambios de comportamiento.
