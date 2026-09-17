---
type: task
status: in_progress
id: task-migrate-weightentrymodal-to-quantitystepper
title: Migrate WeightEntryModal to QuantityStepper
assignee: Arggon
branch: feat/task-migrate-weightentrymodal-to-quantitystepper
parent: story-arggon-adoption
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:12.566Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-migrate-weightentrymodal-to-quantitystepper
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-migrate-weightentrymodal-to-quantitystepper.md
  Leaves live only under a story. id is the filename stem: task-migrate-weightentrymodal-to-quantitystepper.
  CLI `arggon create task migrate-weightentrymodal-to-quantitystepper` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate WeightEntryModal to QuantityStepper

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #153. WeightEntryModal sigue renderizando un input crudo para peso (duplicación del patrón; ya alineado a la constante del step tras #153). Migrarlo a QuantityStepper para unificar UX y evitar divergencias futuras.
