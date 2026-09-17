---
type: task
status: in_progress
id: task-pos-mobile-add-item-header-confirm-intended-layout
title: "POS mobile add-item header: confirm intended layout"
assignee: Arggon
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T17:57:44.477Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-pos-mobile-add-item-header-confirm-intended-layout.md
  Leaves live only under a story. id is the filename stem: task-pos-mobile-add-item-header-confirm-intended-layout.
  CLI `arggon create task pos-mobile-add-item-header-confirm-intended-layout` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# POS mobile add-item header: confirm intended layout

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W07 (PR #95). La spec original de `pos-add-item-modal-072` requería un header horizontal con miniatura; el código lo tiene apilado verticalmente en mobile. La spec ahora registra la realidad. Confirmar con producto si el layout horizontal era la intención (→ implementar) o si lo apilado es correcto (→ nada que hacer).

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): el layout APILADO vertical actual es el correcto para pantallas angostas (mejor legibilidad que el header horizontal de la spec original 072). Cierre no-op: la spec ya registra la realidad; nada que implementar.
