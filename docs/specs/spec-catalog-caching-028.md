---
spec_id: catalog-caching-028
title: Catalog Caching
status: implemented
created: 2026-09-16
---

# Spec: Catalog Caching (catalog-caching-028)

## Purpose

Improve catalog and price lookup performance by caching product catalog and store-specific price resolution with `IDistributedCache`.

## Design

Migrated verbatim from `openspec/specs/catalog-caching/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`catalog-caching` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Product catalog cached with IDistributedCache
The system SHALL cache `ProductRepository.GetCatalogAsync()` results using `IDistributedCache` with a 60-second TTL. The catalog is a **global catalog** of all active products and is NOT scoped to a single store. The cache SHALL be invalidated when products are created, updated, or soft-deleted. When the catalog is requested with `page`/`pageSize`, the paginated result SHALL be derived from the cached global catalog without an additional full-table database load.

#### Scenario: Product catalog returns cached data
- **WHEN** `GetCatalogAsync` is called twice within 60 seconds
- **THEN** the second call SHALL return cached data without hitting the database

#### Scenario: Product creation invalidates cache
- **WHEN** a product is created via `ProductService.CreateAsync`
- **THEN** the catalog cache SHALL be invalidated

#### Scenario: Cache miss falls back to DB
- **WHEN** the cache is empty or unavailable
- **THEN** the system SHALL query the database directly and repopulate the cache

#### Scenario: Paginated catalog reads from the global cache
- **WHEN** a client requests the catalog with `page`/`pageSize`
- **THEN** the paginated page SHALL be served from the cached global catalog
- **AND** the catalog SHALL NOT be filtered by the requesting user's store

### Requirement: Store price resolution cached with IDistributedCache
The system SHALL cache store-specific product prices using `IDistributedCache` with a 30-second TTL. Both `GetPriceAsync` and `GetPricesAsync` SHALL use the cache layer.

#### Scenario: Price returns cached value
- **WHEN** `GetPriceAsync` is called for the same product and store within 30 seconds
- **THEN** the cached price SHALL be returned without querying the database

#### Scenario: Price cache invalidation
- **WHEN** a store product price is updated
- **THEN** the corresponding price cache entry SHALL be invalidated

### Verification checklist

- [ ] Product catalog cached with IDistributedCache — scenarios below stay green
- [ ] Store price resolution cached with IDistributedCache — scenarios below stay green

