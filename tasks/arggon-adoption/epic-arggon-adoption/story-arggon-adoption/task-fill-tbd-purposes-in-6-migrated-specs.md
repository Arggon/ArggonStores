---
type: task
status: done
id: task-fill-tbd-purposes-in-6-migrated-specs
title: Fill TBD purposes in 6 migrated specs
assignee: Arggon
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-fill-tbd-purposes-in-6-migrated-specs.md
  Leaves live only under a story. id is the filename stem: task-fill-tbd-purposes-in-6-migrated-specs.
  CLI `arggon create task fill-tbd-purposes-in-6-migrated-specs` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fill TBD purposes in 6 migrated specs

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Specs con `TBD` heredado del sync de OpenSpec en el Purpose (warn todo-marker de spec analyze): spec-pos-shift-modals-079, spec-product-emoji-mapping-083, spec-restock-deep-link-091, spec-shift-header-badge-103, spec-shift-onboarding-104, spec-storefront-hero-121. Redactar un Purpose real por capacidad (el resto del contenido ya es válido); son advertencias, no bloqueantes.

### 2026-09-16 @Arggon
Resuelto dentro del refactor por olas: 083 (emoji) y 121 (hero) en W06 (PR #94); 079 (shift-modals), 103 (shift-badge), 104 (shift-onboarding) y 091 (restock-deep-link) en W08 (PR #96). `spec analyze` todo-marker: 6 → 0. Cada Purpose se redactó desde el código verificado, no como relleno.
