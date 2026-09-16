---
type: task
status: todo
id: task-decompose-pages-over-size-budget-storefront-inventory
title: "Decompose pages over size budget (Storefront, Inventory)"
parent: story-arggon-adoption
labels: [architectural-debt]
created: "2026-09-16"
updated: "2026-09-16"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-decompose-pages-over-size-budget-storefront-inventory.md
  Leaves live only under a story. id is the filename stem: task-decompose-pages-over-size-budget-storefront-inventory.
  CLI `arggon create task decompose-pages-over-size-budget-storefront-inventory` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Decompose pages over size budget (Storefront, Inventory)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (task-refactor-specs-w09-inventory-dashboard, PR #97). Presupuesto de descomposición (`spec-inventory-component-decomposition-056`, cap 300 líneas) violado: `Storefront.razor.cs` 719 líneas (+186 razor), `Inventory.razor.cs` 413; no existe el componente `StorefrontCatalog` que la spec describe. Extraer subcomponentes/catálogo según la spec.
