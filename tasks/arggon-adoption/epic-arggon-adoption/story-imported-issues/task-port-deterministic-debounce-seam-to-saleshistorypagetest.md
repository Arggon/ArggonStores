---
type: task
status: todo
id: task-port-deterministic-debounce-seam-to-saleshistorypagetest
title: Port deterministic debounce seam to SalesHistoryPageTest
parent: story-imported-issues
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-port-deterministic-debounce-seam-to-saleshistorypagetest.md
  Leaves live only under a story. id is the filename stem: task-port-deterministic-debounce-seam-to-saleshistorypagetest.
  CLI `arggon create task port-deterministic-debounce-seam-to-saleshistorypagetest` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Port deterministic debounce seam to SalesHistoryPageTest

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: investigacion de task-issue-26 (4 corridas: unico flake restante = SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes, poll de wall-clock de 5s que muere bajo carga; 2/4 corridas fallaron). Fix: porte el seam SearchDebounceTaskForTests a SalesHistory.razor (como #158 Storefront y #216 Inventory) y reescribir los 2 tests DebouncedSearch awaiting el task. task-port-deterministic-debounce-seam-to-inventorypagetest (#216) es el precedente exacto y NO cubre SalesHistory.
