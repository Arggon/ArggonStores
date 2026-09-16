---
spec_id: server-side-pagination-096
title: Server Side Pagination
status: implemented
created: 2026-09-16
---

# Spec: Server Side Pagination (server-side-pagination-096)

## Purpose

Ensure every list endpoint returns a paginated response and that filtering, aggregation, and pagination are pushed down to the database so large result sets do not consume server memory.

## Design

Migrated verbatim from `openspec/specs/server-side-pagination/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`server-side-pagination` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: List endpoints return paginated responses
Every API endpoint that returns a list of records SHALL accept `page` (1-based) and `pageSize` query parameters and SHALL return the shared `PaginatedResponse<T>` wrapper containing the current page, page size, total count, and total pages.

#### Scenario: Endpoint returns a page of results
- **WHEN** a client requests a list endpoint with `page=2&pageSize=25`
- **THEN** the endpoint SHALL return only the 25 records for page 2
- **AND** the response SHALL include `Page=2`, `PageSize=25`, `TotalCount`, and the derived `TotalPages`
- **AND** no more records SHALL be loaded into memory than the requested page

#### Scenario: Default pagination applied
- **WHEN** a client calls a list endpoint without `page` or `pageSize`
- **THEN** sensible defaults SHALL be applied (page 1 with a bounded page size)

### Requirement: Marketplace search is paginated
The `MarketplaceController.Search` endpoint SHALL accept `page`/`pageSize` and SHALL return a `PaginatedResponse<SearchResult>`. Pagination SHALL be applied at the product-result level, after stock, price, and (when provided) distance are resolved.

#### Scenario: Marketplace search returns a page of products
- **WHEN** a client searches the marketplace with `page=1&pageSize=20`
- **THEN** the endpoint SHALL return the first 20 matching products, each with its list of stores
- **AND** `TotalCount` SHALL reflect the full number of matching products

### Requirement: Product catalog is global and paginated
The product catalog is a global catalog of all active products (not scoped to a store). The catalog endpoint SHALL accept `page`/`pageSize` and SHALL return a `PaginatedResponse<ProductCatalogDto>`.

#### Scenario: Catalog returns all active products across pages
- **WHEN** a client requests the catalog with `page`/`pageSize`
- **THEN** the endpoint SHALL return active products from the global catalog for the requested page, independent of any single store

#### Scenario: Catalog is not restricted by store
- **WHEN** an authenticated store user requests the catalog
- **THEN** the response SHALL include the global catalog and SHALL NOT be filtered to that user's store

### Requirement: Filtering and aggregation pushed to the database
List and aggregation queries SHALL be filtered, aggregated (SUM/AVG/COUNT/GROUP BY), ordered, and paginated in the database rather than in memory. Services SHALL NOT load full tables via `GetAllAsync()` and then apply LINQ-to-Objects on result sets larger than 100 records.

#### Scenario: Aggregations computed by the database
- **WHEN** a dashboard or statistics request is made
- **THEN** the SUM, AVG, COUNT, and GROUP BY computations SHALL be executed by the database
- **AND** the service SHALL NOT materialize full tables into memory to compute them

#### Scenario: Client-side evaluation only for small result sets
- **WHEN** a service processes a result set of 100 or fewer records
- **THEN** client-side LINQ evaluation SHALL be permitted
- **AND** for larger result sets the filtering, ordering, and pagination SHALL be executed in the database

### Verification checklist

- [ ] List endpoints return paginated responses — scenarios below stay green
- [ ] Marketplace search is paginated — scenarios below stay green
- [ ] Product catalog is global and paginated — scenarios below stay green
- [ ] Filtering and aggregation pushed to the database — scenarios below stay green

