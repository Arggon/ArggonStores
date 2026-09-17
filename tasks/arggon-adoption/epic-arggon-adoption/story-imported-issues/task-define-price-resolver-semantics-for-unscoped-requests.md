---
type: task
status: in_progress
id: task-define-price-resolver-semantics-for-unscoped-requests
title: Define price resolver semantics for unscoped requests
assignee: Arggon
branch: feat/task-define-price-resolver-semantics-for-unscoped-requests
parent: story-imported-issues
labels: [api]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:12.115Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-define-price-resolver-semantics-for-unscoped-requests
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-define-price-resolver-semantics-for-unscoped-requests.md
  Leaves live only under a story. id is the filename stem: task-define-price-resolver-semantics-for-unscoped-requests.
  CLI `arggon create task define-price-resolver-semantics-for-unscoped-requests` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Define price resolver semantics for unscoped requests

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #122 (bug-pagination-underfills-pages-with-price-filter). StoreProductPriceResolver.GetPriceAsync/GetPricesAsync devuelven 0 para requests sin storeId, y con múltiples filas de precio por producto devuelven el valor de una fila arbitraria (no el máximo ni el menor). Hoy la ruta unscoped no se expone por HTTP (StorefrontController exige subdominio), así que el DTO muestra Price 0 solo en uso interno/test. Antes de exponer marketplace sin tienda: definir semántica (cualquier precio configurado → cuál: max, min, o precio base de producto) + test.

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (a) - documentar el contrato actual (unscoped no soportado: Price 0, fila arbitraria) en el resolver; la semantica real (max/min/base) se definira recien si marketplace sin tienda se convierte en feature.
