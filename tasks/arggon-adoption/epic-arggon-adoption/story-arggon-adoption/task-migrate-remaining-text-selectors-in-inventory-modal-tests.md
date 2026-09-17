---
type: task
status: in_progress
id: task-migrate-remaining-text-selectors-in-inventory-modal-tests
title: Migrate remaining text selectors in inventory modal tests
assignee: Arggon
branch: feat/task-migrate-remaining-text-selectors-in-inventory-modal-tests
parent: story-arggon-adoption
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:29.718Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-migrate-remaining-text-selectors-in-inventory-modal-tests
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-migrate-remaining-text-selectors-in-inventory-modal-tests.md
  Leaves live only under a story. id is the filename stem: task-migrate-remaining-text-selectors-in-inventory-modal-tests.
  CLI `arggon create task migrate-remaining-text-selectors-in-inventory-modal-tests` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate remaining text selectors in inventory modal tests

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #161 (task-issue-25). Quedan 2 selectores por texto Cancelar en InventoryDescriptionModalTest e InventoryDeleteConfirmationTest (componentes fuera del layout compartido PosAddItemModalLayout). Agregar data-testid y migrar, mismo patron que #161.
