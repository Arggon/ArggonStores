---
type: bug
status: in_progress
id: bug-webhook-transient-detection-uses-message-substring
title: Webhook transient detection uses message substring
assignee: Arggon
branch: fix/bug-webhook-transient-detection-uses-message-substring
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T19:59:00.821Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-webhook-transient-detection-uses-message-substring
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
