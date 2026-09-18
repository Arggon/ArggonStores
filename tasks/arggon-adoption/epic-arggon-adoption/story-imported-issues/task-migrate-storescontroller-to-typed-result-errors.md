---
type: task
status: todo
id: task-migrate-storescontroller-to-typed-result-errors
title: Migrate StoresController to typed Result errors
parent: story-imported-issues
labels: [api, security]
created: "2026-09-17"
updated: "2026-09-17"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-migrate-storescontroller-to-typed-result-errors.md
  Leaves live only under a story. id is the filename stem: task-migrate-storescontroller-to-typed-result-errors.
  CLI `arggon create task migrate-storescontroller-to-typed-result-errors` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate StoresController to typed Result errors

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #208 (task-api-endurecer-register). Quedan sitios de echo ex.Message en StoresController (Create, Update, GetProducts, SelectProducts, UpdateInventory, UpdateStoreProductPrice) - todos tras Authorize/Manager (riesgo menor que el Register anonimo), pero el mismo patron de future-leak. Migrar el controlador completo al patron Result codificado con ErrorHttpMapper, como se hizo para Register.
