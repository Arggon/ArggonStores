---
type: task
status: in_progress
id: task-unify-receiptservice-weight-decimals-with-sale-step
title: Unify ReceiptService weight decimals with sale step
assignee: Arggon
parent: story-arggon-adoption
labels: [api, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:52:31.770Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-unify-receiptservice-weight-decimals-with-sale-step.md
  Leaves live only under a story. id is the filename stem: task-unify-receiptservice-weight-decimals-with-sale-step.
  CLI `arggon create task unify-receiptservice-weight-decimals-with-sale-step` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unify ReceiptService weight decimals with sale step

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #153 (task-unify-weight-quantity-step). ReceiptService (recepción de stock) sigue aceptando pesos arbitrarios de 2 decimales: el intake puede crear stock en pasos que el step de venta (0.1) nunca podrá liquidar completamente. Decidir: validar recepción al mismo step, o documentar explícitamente que recepción es un dominio distinto (báscula industrial) con conciliación propia.

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): la recepcion aceptar DOS DECIMALES y es correcto - se alinea TODO el sistema a dos decimales (recepcion, carrito, venta, steppers). Esto revierte el paso canonico 0.1 de #153: el canonicopasa a ser 'hasta 2 decimales'. Se ejecuta como tarea de alineacion aparte (se crea a continuacion); este item cierra con esa alineacion (recepcion ya cumple).
