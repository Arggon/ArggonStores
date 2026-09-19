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

### 2026-09-19 @Arggon
Ejecutado en worktree (branch feat/task-remove-dead-invalidateallpricecachesasync-no-op).

Evidencia del no-op (grep previo, repo-wide): `InvalidateAllPriceCachesAsync` aparecia UNA sola vez en codigo — la implementacion con cuerpo vacio en StoreProductPriceResolver.cs (Infrastructure, linea 261). La interfaz IStoreProductPriceResolver (Domain) ya no lo declaraba (solo GetPriceAsync/GetPricesAsync/InvalidatePriceCacheAsync). Cero callers en src y tests; las unicas otras coincidencias eran registros historicos en tasks/*.md (tabla y verdicto de PR #206), dejados intactos como historia.

Eliminado: el metodo de la implementacion (4 lineas). Sin members huerfanos: cuerpo vacio, sin usings propios; doc comments y helpers (TryGetStringAsync/TrySetAsync/TryRemoveAsync) quedan usados por los metodos vivos.

Verificacion: dotnet build raiz verde (0 errores; 72 warnings preexistentes de Web.Tests, ajenos). dotnet test tests/ArggonStores.Web.Tests: 1384/1384 passed. Api.Tests no corridos: el grep mostro que ningun test referenciaba el metodo (IntegrationTestFactory/CacheFailureDegradationTests etc. mockean IStoreProductPriceResolver, que nunca tuvo ese miembro en esta branch). arggon validate ok:true antes del commit; pre-commit dotnet format limpio. Acceptance [x] real en el md del item.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #458 — grep pre-remoción documentado (solo la implementación, la interfaz ya no lo declaraba — desvío del comment original correctamente señalado); método de 4 líneas eliminado sin huérfanos; build + suite Web 1384/1384; Api.Tests justificadamente no necesarios (mockean la interfaz que nunca tuvo el miembro). Mergeado en dev.
