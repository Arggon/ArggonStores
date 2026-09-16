---
type: bug
status: in_progress
id: bug-stock-version-bump-failure-leaves-stale-version-after-commit
title: Stock version bump failure leaves stale version after commit
assignee: Arggon
branch: fix/bug-stock-version-bump-failure-leaves-stale-version-after-commit
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:46:55.382Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-stock-version-bump-failure-leaves-stale-version-after-commit
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-stock-version-bump-failure-leaves-stale-version-after-commit.md
  Leaves live only under a story. id is the filename stem: bug-stock-version-bump-failure-leaves-stale-version-after-commit.
  CLI `arggon create bug stock-version-bump-failure-leaves-stale-version-after-commit` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Stock version bump failure leaves stale version after commit

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [x] A post-commit `BumpAsync` failure never fails the already-committed business operation (sale, order, adjustment, catalog mutation)
- [x] Bounded retry: initial attempt + 2 retries with linear backoff inside `StockVersionService.BumpAsync`
- [x] On exhaustion, an Error-level (alert-worthy) log is emitted naming the store, the attempts, and the 1 hour TTL self-heal window
- [x] Single implementation covers all 12 post-commit bump call sites (SaleService x3, OrderService x2, ProductService x3, StoreProductService x2, StoreProductPriceService, StoreInventoryService) via the shared `IStockVersionService`
- [x] Tests: bump throwing (write-failing cache double) -> operation succeeds, 3 write attempts, Error logged with TTL; healthy path unchanged (version changes each bump); cancellation still propagates. `spec-stock-version-108` scenario updated to the mitigated behavior
- [x] `dotnet build` green; full `tests/ArggonStores.Api.Tests` green (1004 passed)

## Notes

### 2026-09-16 @Arggon
Origen: ola W04 (task-refactor-specs-w04-cart-server, PR #91). `BumpAsync` del version-cache se hace await post-commit sin guard en `SaleService`/`OrderService` etc.: si el bump falla, la mutación ya está commiteada pero la versión queda stale y los clientes no se invalidan. `spec-stock-version-108` documenta el escenario como comportamiento real (gap verificado). Mitigar: retry/outbox del bump o degradación tolerante con log de alerta.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #121: tolerancia en la implementación única de IStockVersionService (cubre los 12 call sites post-commit sin tocar callers; mocks de interface siguen válidos) — 3 intentos con backoff lineal, cancelación se propaga, agotamiento → log Error con store/TTL (1h self-heal). Spec stock-version-108 actualizada. 1004/1004. Outbox anotado como fix de largo plazo; hallazgo: FailingDistributedCache solo falla lecturas (se agregó double write-failing en el test).
