---
type: task
status: in_progress
id: task-remove-dead-invalidateallpricecachesasync-no-op
title: Remove dead InvalidateAllPriceCachesAsync no-op
assignee: Arggon
branch: feat/task-remove-dead-invalidateallpricecachesasync-no-op
parent: story-arggon-adoption
labels: [api, cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:37.266Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-remove-dead-invalidateallpricecachesasync-no-op
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-remove-dead-invalidateallpricecachesasync-no-op.md
  Leaves live only under a story. id is the filename stem: task-remove-dead-invalidateallpricecachesasync-no-op.
  CLI `arggon create task remove-dead-invalidateallpricecachesasync-no-op` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Remove dead InvalidateAllPriceCachesAsync no-op

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] `InvalidateAllPriceCachesAsync` eliminado de `StoreProductPriceResolver` (Infrastructure) — era no-op con cuerpo vacío.
- [x] Sin callers: grep repo-wide de `InvalidateAllPriceCachesAsync` (src + tests) da 0 matches en código tras la remoción; la interfaz `IStoreProductPriceResolver` ya no lo declaraba, no quedaron members huérfanos (el método era vacío, sin usings propios).
- [x] `dotnet build` raíz verde: 0 errores.
- [x] Verificación de tests: `dotnet test tests/ArggonStores.Web.Tests` 1384/1384 passed. Api.Tests no corridos: el grep previo mostró que ningún test referenciaba el método (únicas coincidencias eran registros históricos en `tasks/*.md`).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #206 (task-cache-write-paths). InvalidateAllPriceCachesAsync es un no-op muerto que permanece en IStoreProductPriceResolver/StoreProductPriceResolver. Eliminar de interface e implementacion + barrer callers (si existen).
