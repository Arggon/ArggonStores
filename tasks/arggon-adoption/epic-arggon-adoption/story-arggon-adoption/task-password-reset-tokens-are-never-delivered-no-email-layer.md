---
type: task
status: in_progress
id: task-password-reset-tokens-are-never-delivered-no-email-layer
title: Password reset tokens are never delivered (no email layer)
assignee: Arggon
branch: feat/task-password-reset-tokens-are-never-delivered-no-email-layer
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:04.169Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-password-reset-tokens-are-never-delivered-no-email-layer
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-password-reset-tokens-are-never-delivered-no-email-layer.md
  Leaves live only under a story. id is the filename stem: task-password-reset-tokens-are-never-delivered-no-email-layer.
  CLI `arggon create task password-reset-tokens-are-never-delivered-no-email-layer` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Password reset tokens are never delivered (no email layer)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W01 (PR #90). `spec-customer-accounts-041`: los tokens de reset se generan y persisten pero nunca se entregan al usuario — no existe capa de envío de email. El self-service de reset está incompleto end-to-end. Decidir producto: implementar delivery (provider de email) o retirar el flujo de la spec hasta que exista.

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (b) - retirar/deshabilitar el flujo de reset self-service hasta que exista capa de email (los tokens generados y nunca entregados son UX rota). Implementar la capa de email (provider externo) como feature separada cuando se prioricen notificaciones. No borrar tokens historicos ni infra de hash - solo el flujo de solicitude/entrega.
