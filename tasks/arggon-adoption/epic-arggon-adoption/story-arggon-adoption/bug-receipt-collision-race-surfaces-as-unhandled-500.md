---
type: bug
status: in_progress
id: bug-receipt-collision-race-surfaces-as-unhandled-500
title: Receipt collision race surfaces as unhandled 500
assignee: Arggon
branch: fix/bug-receipt-collision-race-surfaces-as-unhandled-500
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:16:45.125Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-receipt-collision-race-surfaces-as-unhandled-500
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-receipt-collision-race-surfaces-as-unhandled-500.md
  Leaves live only under a story. id is the filename stem: bug-receipt-collision-race-surfaces-as-unhandled-500.
  CLI `arggon create bug receipt-collision-race-surfaces-as-unhandled-500` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Receipt collision race surfaces as unhandled 500

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W03 (task-refactor-specs-w03-api-data-contracts, PR #92). Carrera de número de recibo misma tienda (productos distintos) pega el unique index y sube como 500 no manejado — deuda ya anotada en `SaleService.cs:172`. `spec-receipt-count-query-088` documenta el comportamiento real. Mitigar: catch → 409 con reintento de numeración, o asignación atómica (secuencia por tienda).
