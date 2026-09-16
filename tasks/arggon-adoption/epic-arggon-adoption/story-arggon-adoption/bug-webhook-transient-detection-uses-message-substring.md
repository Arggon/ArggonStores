---
type: bug
status: todo
id: bug-webhook-transient-detection-uses-message-substring
title: Webhook transient detection uses message substring
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-webhook-transient-detection-uses-message-substring.md
  Leaves live only under a story. id is the filename stem: bug-webhook-transient-detection-uses-message-substring.
  CLI `arggon create bug webhook-transient-detection-uses-message-substring` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Webhook transient detection uses message substring

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W02 del refactor de specs (task-refactor-specs-w02-api-core, PR #89). `WebhookEventProcessor.IsTransient` clasifica excepciones transitorias vía `ex.Message.Contains("Insufficient stock")` — viola el contrato de `spec-result-error-handling-092` (clasificación por tipo/Resultado, no por texto del mensaje). Frágil ante cambios de copy y localización. Migrar a tipo de error tipado (Result error code) con test de regresión.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #103 revisado: IsTransient ahora clasifica solo por tipo (InsufficientStockException transitorio; DomainValidationException genérica pasa a permanente — correcto, antes solo era transitoria por substring y el brazo or DomainValidationException estaba muerto). Productores migrados (OrderService x3, StoreInventory.DeductStock); semántica de retry preservada; tests de regresión con copy localizado. 966/966 Api.Tests. Hallazgo: el fallback legacy Contains("Insufficient stock") en StorefrontCartState.cs ya está trackeado en task-issue-34 — no requiere nuevo ítem.
