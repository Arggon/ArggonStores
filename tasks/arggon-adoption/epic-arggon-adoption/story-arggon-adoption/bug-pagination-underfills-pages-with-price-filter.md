---
type: bug
status: in_progress
id: bug-pagination-underfills-pages-with-price-filter
title: Pagination underfills pages with price filter
assignee: Arggon
branch: fix/bug-pagination-underfills-pages-with-price-filter
parent: story-arggon-adoption
labels: [bug]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:46:49.289Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-pagination-underfills-pages-with-price-filter
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-pagination-underfills-pages-with-price-filter.md
  Leaves live only under a story. id is the filename stem: bug-pagination-underfills-pages-with-price-filter.
  CLI `arggon create bug pagination-underfills-pages-with-price-filter` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Pagination underfills pages with price filter

## Context

`StorefrontProductService.GetProductsAsync` filtered out products without a positive resolved price AFTER the repository paging (`.Where(p => resolvedPrices.GetValueOrDefault(p.Id) > 0)` on the already-paged list), and the repository only applied a price filter on the storeId-scoped path - the unscoped (marketplace) path had none. Result: under-filled pages and a `TotalCount` larger than the displayed items, violating spec-storefront-catalog-pagination-119 / spec-server-side-pagination-096.

## Acceptance

- [x] Priceable filter (StoreProductPrices.Price > 0, store-scoped when storeId given, any-store otherwise) is part of the repository query BEFORE Skip/Take and before the count, in BOTH scoped and unscoped paths (`StorefrontProductRepository.GetActiveWithStockAsync`).
- [x] Post-paging in-memory price filter removed from `StorefrontProductService.GetProductsAsync`; ordering (`Name, Id`) unchanged; Pagination.MaxPage/ToSkip behavior untouched.
- [x] Red->green PostgreSQL integration tests prove page fullness + TotalCount for both paths (`StorefrontProductRepositoryPagingTests`); unit tests updated to the new contract.
- [x] Root `dotnet build` clean; full `tests/ArggonStores.Api.Tests` suite green (1003 passed, 0 failed).

## Notes

### 2026-09-16 @Arggon
Origen: ola W03 (task-refactor-specs-w03-api-data-contracts, PR #92). En `StorefrontProductService` el filtro de productos sin precio se aplica DESPUÉS del paging (el filtro por precio en el repo solo aplica cuando hay storeId scoping): páginas pueden venir sub-cargadas y `TotalCount` sobrepasa. `spec-storefront-catalog-pagination-119`/`spec-server-side-pagination-096` documentan el contrato esperado. Empujar el filtro de precio al query de repo antes de paginar.
