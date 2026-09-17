---
type: task
status: in_progress
id: task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure
title: Cache write paths unguarded (stale up to TTL on failure)
assignee: Arggon
branch: feat/task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:30:55.922Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure.md
  Leaves live only under a story. id is the filename stem: task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure.
  CLI `arggon create task cache-write-paths-unguarded-stale-up-to-ttl-on-failure` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Cache write paths unguarded (stale up to TTL on failure)

## Context

Filed from the PR #104 review (which made cache READS fail-open, specs/catalog-caching-028): cache WRITE/invalidation paths were still unguarded, so a cache outage after a committed mutation (or during a read-through fill) would throw and fail the request/operation. Since filing, the PR #188-era work made `StockVersionService.BumpAsync` tolerant (bounded retry + Error log, spec-stock-version-108). This item completes the same fail-open pattern for the remaining write paths.

Decision on classification: **every cache write in the codebase runs either (a) after a committed mutation (invalidation/version bumps — all callers call them post-`SaveChangesAsync`) or (b) as a read-through fill after a successful DB read.** There are no pre-mutation cache maintenance sites, so all writes get the same treatment: bounded retry (3 attempts, 50 ms base delay), then an alert-worthy Error log naming the stale/uncached window; only real cancellation (`OperationCanceledException` with a cancelled token) propagates.

## Acceptance

- [x] Audit of all cache write/invalidation call sites (`grep SetStringAsync|RemoveAsync` over `src/api`), classified by when they run:

  | # | Call site | Kind | Runs after committed mutation? | Disposition |
  |---|-----------|------|--------------------------------|-------------|
  | 1 | `StockVersionService.BumpAsync` → Set (version, 1 h TTL) | post-commit bump | Yes | **Already covered** (PR #188-era; reference implementation) |
  | 2 | `StockVersionService.GetAsync` | read | — | Already covered (fail-open read, PR #104) |
  | 3 | `ProductRepository.GetAllAsync` → Set (fill) | read-through fill | No (DB read succeeded) | **Added**: `TrySetAsync` guard |
  | 4 | `ProductRepository.GetCatalogAsync` → Set (fill) | read-through fill | No | **Added**: `TrySetAsync` guard |
  | 5 | `ProductRepository.InvalidateProductCacheAsync` → Remove ×2 | post-commit invalidation | Yes (ProductService Create/Update/SoftDelete) | **Added**: `TryRemoveAsync` guard |
  | 6 | `StoreProductPriceResolver.GetPriceAsync` → Set (fill) | read-through fill | No | **Added**: `TrySetAsync` guard |
  | 7 | `StoreProductPriceResolver.GetPricesAsync` → Set (fill) | read-through fill | No | **Added**: `TrySetAsync` guard |
  | 8 | `StoreProductPriceResolver.InvalidatePriceCacheAsync` → Set (version, 1 h) + Remove (30 s) | post-commit invalidation | Yes (ProductService.UpdateAsync, StoreProductPriceService.SetPrice) | **Added**: `TrySetAsync` + `TryRemoveAsync` guards |
  | 9 | `StoreProductPriceResolver.InvalidateAllPriceCachesAsync` | no-op (empty body) | — | Nothing to guard |

- [x] Cache write failures never fail an already-committed business operation or a completed DB read: all remaining unguarded sites route through per-service `TrySetAsync`/`TryRemoveAsync` helpers mirroring `BumpAsync`'s style (bounded retry + Error log with the TTL window in the message); no new shared machinery.
- [x] Tests: write-failing cache double (`WriteFailingDistributedCache`) proves business result still returned, bounded retries (3 attempts per operation), both invalidation keys attempted, and Error-level alert logs naming the stale window (`ProductRepositoryCatalogTests`, `CacheFailureDegradationTests`); existing `StockVersionServiceBumpToleranceTests` unchanged and green.

## Notes

- Verification: `dotnet build` (root `ArggonStores.slnx`, 0 errors) and `dotnet test tests/ArggonStores.Api.Tests` all green (Testcontainers PostgreSQL).
- Semantics kept explicit per site: failed read-through fill → entry stays unwritten (reads keep hitting DB); failed invalidation/removal → clients may serve stale data until entry TTL (60 s catalog keys / 30 s price keys / 1 h version keys) or next successful write.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #206: auditoria completa - todo sitio de escritura corre post-commit (no hay maintenance pre-mutacion), todas tolerantes ahora: read-through fills (GetAll/Catalog/GetPrice(s)) que antes dejaban escapar fallo de cache en una lectura sana, InvalidateProductCache 2x Remove, InvalidatePriceCache (bump 1h + Remove 30s); helpers TrySetAsync/TryRemoveAsync espejando BumpAsync (3 intentos, Error con TTL en el mensaje). WriteFailingDistributedCache + CapturingLogger compartidos. 1057/1057. Follow-up archivado: InvalidateAllPriceCachesAsync es no-op muerto en la interface.
