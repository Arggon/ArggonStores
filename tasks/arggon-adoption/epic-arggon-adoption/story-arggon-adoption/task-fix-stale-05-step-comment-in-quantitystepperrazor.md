---
type: task
status: in_progress
id: task-fix-stale-05-step-comment-in-quantitystepperrazor
title: Fix stale 0.5-step comment in QuantityStepper.razor
assignee: Arggon
branch: feat/task-fix-stale-05-step-comment-in-quantitystepperrazor
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:34.538Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-fix-stale-05-step-comment-in-quantitystepperrazor
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-fix-stale-05-step-comment-in-quantitystepperrazor.md
  Leaves live only under a story. id is the filename stem: task-fix-stale-05-step-comment-in-quantitystepperrazor.
  CLI `arggon create task fix-stale-05-step-comment-in-quantitystepperrazor` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix stale 0.5-step comment in QuantityStepper.razor

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W05 (PR #93). El comentario en `QuantityStepper.razor` afirma pasos de 0.5 para líneas de peso del storefront, pero los call sites usan 0.1 en todos lados (verificado en W05, consistente con `spec-server-cart-unit-type-095`). Ajustar el comentario (o el step si la intención era 0.5 — verificar con producto).
