---
type: bug
status: in_progress
id: bug-unguarded-onchange-invocations-break-co-subscribers
title: Unguarded OnChange invocations break co-subscribers
assignee: Arggon
branch: fix/bug-unguarded-onchange-invocations-break-co-subscribers
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T19:59:02.282Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-unguarded-onchange-invocations-break-co-subscribers
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-unguarded-onchange-invocations-break-co-subscribers.md
  Leaves live only under a story. id is the filename stem: bug-unguarded-onchange-invocations-break-co-subscribers.
  CLI `arggon create bug unguarded-onchange-invocations-break-co-subscribers` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unguarded OnChange invocations break co-subscribers

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (task-refactor-specs-w09-inventory-dashboard, PR #97). `AuthState`, `CustomerSessionState` y `ToastService` invocan `OnChange?.Invoke()` sin try/catch por suscriptor: una excepción de un subscriber rompe a los demás y al llamador. `spec-state-container-error-isolation-105` quedó scoped a los contenedores de carrito (que sí aíslan, verificado). Aplicar el mismo patrón de aislamiento a los tres servicios + tests.
