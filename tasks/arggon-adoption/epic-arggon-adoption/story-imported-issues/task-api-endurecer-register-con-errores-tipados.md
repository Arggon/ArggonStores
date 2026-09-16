---
type: task
status: todo
id: task-api-endurecer-register-con-errores-tipados
title: "API: endurecer Register con errores tipados"
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-16"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-api-endurecer-register-con-errores-tipados.md
  Leaves live only under a story. id is the filename stem: task-api-endurecer-register-con-errores-tipados.
  CLI `arggon create task api-endurecer-register-con-errores-tipados` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# API: endurecer Register con errores tipados

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: code review de task-issue-40 (PR #86). `StoresController.Register` (anónimo) hoy devuelve `ex.Message` de `DomainValidationException` y es seguro solo porque todos los mensajes actuales de `StoreService` son curados para cliente; un throw futuro con detalle interno filtraría a clientes anónimos. Propuesta: errores tipados vía Result (o lista blanca de mensajes) + test de regresión que assertee ausencia de detalle interno.
