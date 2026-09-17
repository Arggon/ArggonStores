---
type: task
status: in_progress
id: task-remove-dead-onfocus-attributes-in-inventory-modals
title: Remove dead onfocus attributes in inventory modals
assignee: Arggon
branch: feat/task-remove-dead-onfocus-attributes-in-inventory-modals
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:37.098Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-remove-dead-onfocus-attributes-in-inventory-modals
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-remove-dead-onfocus-attributes-in-inventory-modals.md
  Leaves live only under a story. id is the filename stem: task-remove-dead-onfocus-attributes-in-inventory-modals.
  CLI `arggon create task remove-dead-onfocus-attributes-in-inventory-modals` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Remove dead onfocus attributes in inventory modals

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: reviews de PR #114 y #132. InventoryDescriptionModal.razor usa onfocus="this.select()" literal (no-op en Blazor WASM sin JS interop) e InventoryStockModal/InventoryPriceModal tienen el mismo patrón inline sobre input DOM crudo — misma clase de vector que el hardening de splatting (#299/#114). Decidir: eliminar el atributo muerto o portarlo a FocusAsync/JS interop real si la selección al focus aporta.
