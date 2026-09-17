---
type: task
status: in_progress
id: task-migrate-unitproductmodal-to-quantitystepper
title: Migrate UnitProductModal to QuantityStepper
assignee: Arggon
branch: feat/task-migrate-unitproductmodal-to-quantitystepper
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:22:26.644Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-migrate-unitproductmodal-to-quantitystepper
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-migrate-unitproductmodal-to-quantitystepper.md
  Leaves live only under a story. id is the filename stem: task-migrate-unitproductmodal-to-quantitystepper.
  CLI `arggon create task migrate-unitproductmodal-to-quantitystepper` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate UnitProductModal to QuantityStepper

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #180 (task-migrate-weightentrymodal-to-quantitystepper). UnitProductModal sigue con input crudo (la otra duplicacion señalada por #153). Migrarlo a QuantityStepper + considerar en el primitivo: exponer el input ref (autofocus al abrir) y opcion Enter-para-confirmar-directo si el flujo POS lo necesita - ambas se perdieron en la migracion del modal de peso y son features del primitivo, no del modal.
