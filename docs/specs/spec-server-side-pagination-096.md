---
spec_id: server-side-pagination-096
title: Server Side Pagination
status: implemented
created: 2026-09-16
---

# Spec: Server Side Pagination (server-side-pagination-096)

## Purpose

Unbounded list reads were loading whole tables into API memory, which degrades latency and can exhaust memory as data grows. This capability pushes filtering, aggregation, and pagination down to the database and gives every list endpoint one shared response shape, so clients page through data and the server never materializes more than the requested page. Invariant: the database, not the application process, does the heavy lifting.

_Migrated from `openspec/specs/server-side-pagination/spec.md` (2026-09-16)._

## Synopsis

Every API list endpoint SHALL accept `page` (1-based) and `pageSize` query parameters and SHALL return the shared `PaginatedResponse<T>` wrapper (page, page size, total count, derived total pages); requests without them SHALL default to page 1 with page size 20, and `pageSize` SHALL be clamped to the 1–100 range. Marketplace search SHALL return a `PaginatedResponse<SearchResult>` paginated at the product-result level, after stock, price, and (when provided) distance are resolved per store. The product catalog SHALL be a global, store-independent paginated read of active products. Filtering, ordering, aggregation (SUM/AVG/COUNT/GROUP BY), and pagination SHALL execute in the database; services SHALL NOT load full tables and apply LINQ-to-Objects on result sets larger than 100 records.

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
- **THEN** page 1 SHALL be used with the default page size of 20
- **AND** a `pageSize` outside the 1–100 range SHALL be clamped into it (non-positive values fall back to 20) without a client error

#### Scenario: Pagination normalization is shared
- **WHEN** any list endpoint normalizes its paging parameters
- **THEN** it SHALL use the single shared `Pagination.Normalize` helper
- **AND** no endpoint SHALL implement its own clamping or defaulting rules

### Requirement: Marketplace search is paginated
The `MarketplaceController.Search` endpoint SHALL accept `page`/`pageSize` and SHALL return a `PaginatedResponse<SearchResult>`. Pagination SHALL be applied at the product-result level, after stock, price, and (when provided) distance are resolved.

#### Scenario: Marketplace search returns a page of products
- **WHEN** a client searches the marketplace with `page=1&pageSize=20`
- **THEN** the endpoint SHALL return the first 20 matching products, each with its list of stores
- **AND** `TotalCount` SHALL reflect the full number of matching products

#### Scenario: Empty search term returns an empty page
- **WHEN** the marketplace search is called without a search term or with a whitespace-only term
- **THEN** the endpoint SHALL return `200 OK` with zero items and `TotalCount` 0
- **AND** no database search query SHALL be executed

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
