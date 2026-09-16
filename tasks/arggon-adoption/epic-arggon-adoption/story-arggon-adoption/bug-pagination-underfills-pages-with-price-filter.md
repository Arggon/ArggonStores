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

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W03 (task-refactor-specs-w03-api-data-contracts, PR #92). En `StorefrontProductService` el filtro de productos sin precio se aplica DESPUÉS del paging (el filtro por precio en el repo solo aplica cuando hay storeId scoping): páginas pueden venir sub-cargadas y `TotalCount` sobrepasa. `spec-storefront-catalog-pagination-119`/`spec-server-side-pagination-096` documentan el contrato esperado. Empujar el filtro de precio al query de repo antes de paginar.
