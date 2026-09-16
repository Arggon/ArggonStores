---
type: bug
status: in_progress
id: bug-cache-read-failures-fail-requests-instead-of-degrading
title: Cache read failures fail requests instead of degrading
assignee: Arggon
branch: fix/bug-cache-read-failures-fail-requests-instead-of-degrading
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T19:58:59.334Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-cache-read-failures-fail-requests-instead-of-degrading
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-cache-read-failures-fail-requests-instead-of-degrading.md
  Leaves live only under a story. id is the filename stem: bug-cache-read-failures-fail-requests-instead-of-degrading.
  CLI `arggon create bug cache-read-failures-fail-requests-instead-of-degrading` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Cache read failures fail requests instead of degrading

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [x] Cache throw during product read (GetCatalogAsync/GetAllAsync) → request succeeds from DB, warning logged (ProductRepository.TryGetStringAsync fail-open)
- [x] Cache throw during price reads (GetPriceAsync/GetPricesAsync, incl. version key) → DB price returned (StoreProductPriceResolver fail-open)
- [x] Cache throw in StockVersionService.GetAsync → degrades to default version "0"
- [x] Cache WRITE/invalidation paths left untouched (no silent swallowing beyond existing behavior)
- [x] Healthy-cache behavior unchanged: TTLs untouched; hit-behavior tests prove stale cached values still served (GetCatalogAsync + GetPriceAsync hit tests)
- [x] New degradation tests in tests/ArggonStores.Api.Tests (FailingDistributedCache double + CacheFailureDegradationTests + ProductRepositoryCatalogTests cases)
- [x] spec-catalog-caching-028 scenario updated: "Cache read failure propagates" → "Cache read failure degrades to the database"
- [x] dotnet build clean; full tests/ArggonStores.Api.Tests green: 972 passed, 0 failed


## Notes

### 2026-09-16 @Arggon
Origen: ola W03 (task-refactor-specs-w03-api-data-contracts, PR #92). Lecturas de `IDistributedCache` sin manejo de excepciones en `ProductRepository.cs` y `StoreProductPriceResolver.cs`: si Redis/cache falla, la request falla en vez de degradar a la DB. `spec-public-endpoint-caching-085` y `spec-catalog-caching-028` documentan los TTLs reales pero el comportamiento de fallo es este gap. Envolver en try/catch con degradación a DB (fail-open) según criticidad.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #104 revisado: TryGetStringAsync fail-open (excluye OperationCanceledException, log Warning con cache key) en ProductRepository/StoreProductPriceResolver; StockVersionService.GetAsync degrada a versión "0" (aceptable: la DB sigue siendo fuente de verdad y las lecturas de precio también son fail-open). Spec catalog-caching-028 actualizada en el mismo PR. 972/972 Api.Tests con suite nueva de degradación. Follow-up archivado: rutas de write/invalidación de cache siguen sin envolver (stale hasta TTL ante fallo).
