---
type: task
status: in_progress
id: task-mirror-storefront-crafted-line-load-filter-in-poscartstate
title: Mirror Storefront crafted-line load filter in PosCartState
assignee: Arggon
branch: feat/task-mirror-storefront-crafted-line-load-filter-in-poscartstate
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:30:55.146Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-mirror-storefront-crafted-line-load-filter-in-poscartstate
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-mirror-storefront-crafted-line-load-filter-in-poscartstate.md
  Leaves live only under a story. id is the filename stem: task-mirror-storefront-crafted-line-load-filter-in-poscartstate.
  CLI `arggon create task mirror-storefront-crafted-line-load-filter-in-poscartstate` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Mirror Storefront crafted-line load filter in PosCartState

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #188 (task-clamp-remaining-crafted-localstorage-surfaces). PosCartState.InitializeAsync no filtra lineas craftadas al cargar (a diferencia del filtro drop-on-load de Storefront): lineas con Quantity/Weight negativas siguen renderizando cantidades negativas (los totales ya saturan a 0 pero el display y las comparaciones de Cart.razor las ven). Espejar el filtro de Storefront cerraria esta clase de ataque en la raiz del POS. Decision de producto menor: drop silencioso vs marcar linea invalida.
