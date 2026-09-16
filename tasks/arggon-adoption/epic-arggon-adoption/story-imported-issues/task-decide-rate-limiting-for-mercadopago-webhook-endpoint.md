---
type: task
status: todo
id: task-decide-rate-limiting-for-mercadopago-webhook-endpoint
title: Decide rate limiting for MercadoPago webhook endpoint
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-decide-rate-limiting-for-mercadopago-webhook-endpoint.md
  Leaves live only under a story. id is the filename stem: task-decide-rate-limiting-for-mercadopago-webhook-endpoint.
  CLI `arggon create task decide-rate-limiting-for-mercadopago-webhook-endpoint` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Decide rate limiting for MercadoPago webhook endpoint

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: auditoría de task-issue-9 (PR #118). POST /api/webhooks/mercadopago es anónimo y no tiene rate limiting — deliberadamente no se limitó allí porque rechazar retries legítimos de MercadoPago rompería la conciliación de pagos; la defensa primaria es la validación de firma del webhook. Decidir producto: (a) dejar sin límite documentando la firma como única defensa, (b) límite generoso alto (p.ej. 100-300/min per-IP) que tolera retries masivos legítimos pero corta flood, o (c) límite solo sobre respuestas inválidas (repeat-offender penalty). No limitar sin revisar SLAs de reintento de MP.
