---
type: task
status: in_progress
id: task-pos-surface-silent-failures-to-cashier
title: "POS: surface silent failures to cashier"
assignee: Arggon
branch: feat/task-pos-surface-silent-failures-to-cashier
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:09.627Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-pos-surface-silent-failures-to-cashier
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-pos-surface-silent-failures-to-cashier.md
  Leaves live only under a story. id is the filename stem: task-pos-surface-silent-failures-to-cashier.
  CLI `arggon create task pos-surface-silent-failures-to-cashier` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# POS: surface silent failures to cashier

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W07 (task-refactor-specs-w07-pos-core, PR #95). Dos fallas silenciosas verificadas: (1) `PendingOrdersSidebar`: fallos de update de estado de órdenes y del refresh inicial son solo log, sin superficie visible para el cajero; (2) escáner de códigos: scans solapados se descartan silenciosamente (`_isProcessingScan`) sin feedback. `spec-pos-pending-orders-polling-077` y `spec-barcode-scanning-010` documentan el comportamiento real. Añadir feedback (toast/banner) o documentar como decisión de producto.
