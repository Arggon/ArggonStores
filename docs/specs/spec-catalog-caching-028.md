---
spec_id: catalog-caching-028
title: Catalog Caching
status: implemented
created: 2026-09-16
---

# Spec: Catalog Caching (catalog-caching-028)

## Purpose

The authenticated POS product catalog and per-store price resolution are read on every POS interaction, but the underlying data changes rarely. Caching them with `IDistributedCache` removes the repeated full-table reads without weakening correctness: catalog and price caches are invalidated when the data they mirror changes (product create/update/soft-delete, price update), and the catalog stays a global read — it is never scoped to the requesting user's store.

_Boundary with `public-endpoint-caching-085`: that spec owns the anonymous HTTP response/output caching of storefront reads; this spec owns the application-level `IDistributedCache` data caches for the authenticated catalog and store price resolution._

_Migrated from `openspec/specs/catalog-caching/spec.md` (2026-09-16)._

## Synopsis

`ProductRepository.GetCatalogAsync()` results SHALL be cached in `IDistributedCache` with a 60-second TTL as a single global entry of all active products, and the entry SHALL be removed when products are created, updated, or soft-deleted. Paginated catalog requests SHALL be served by slicing the cached global catalog in memory, without an additional per-page full-table database load. Store-specific product prices SHALL be cached in `IDistributedCache` with a 30-second TTL, version-bumped per store on price changes; both `GetPriceAsync` and `GetPricesAsync` SHALL go through this cache layer. When a cache entry is absent the system SHALL fall back to querying the database and repopulate the entry.

## Acceptance criteria

### Requirement: Product catalog cached with IDistributedCache
The system SHALL cache `ProductRepository.GetCatalogAsync()` results using `IDistributedCache` with a 60-second TTL. The catalog is a **global catalog** of all active products and is NOT scoped to a single store. The cache SHALL be invalidated when products are created, updated, or soft-deleted. When the catalog is requested with `page`/`pageSize`, the paginated result SHALL be derived from the cached global catalog without an additional full-table database load.

#### Scenario: Product catalog returns cached data
- **WHEN** `GetCatalogAsync` is called twice within 60 seconds
- **THEN** the second call SHALL return cached data without hitting the database

#### Scenario: Product creation invalidates cache
- **WHEN** a product is created via `ProductService.CreateAsync`
- **THEN** the catalog cache SHALL be invalidated

#### Scenario: Product update and soft-delete invalidate the cache
- **WHEN** a product is updated via `ProductService.UpdateAsync` or deactivated via `SoftDeleteAsync`
- **THEN** the catalog cache entry SHALL be removed
- **AND** the next catalog read SHALL reflect the change

#### Scenario: Cache miss falls back to DB
- **WHEN** the cache entry is absent (expired or invalidated)
- **THEN** the system SHALL query the database for active products and repopulate the cache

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
- **WHEN** a store product price is updated (e.g. `ProductService.UpdateAsync` changes the `StoreProductPrice`)
- **THEN** the corresponding price cache entry SHALL be invalidated
- **AND** the next price read for that product and store SHALL reflect the new price

#### Scenario: Price cache miss falls back to DB
- **WHEN** the price cache entry for a product and store is absent
- **THEN** the resolver SHALL read the `StoreProductPrice` from the database and repopulate the cache entry

#### Scenario: Cache read failure degrades to the database
- **WHEN** the distributed cache raises an exception on a catalog or price read (connection failure, timeout, cache outage)
- **THEN** the read degrades to the database source of truth (fail-open) and the request succeeds
- **AND** a warning is logged for the failed cache read
- **AND** cache-hit and cache-miss behavior is unchanged when the cache is healthy (bug-cache-read-failures-fail-requests-instead-of-degrading)

### Verification checklist

- [ ] Product catalog cached with IDistributedCache — scenarios below stay green
- [ ] Store price resolution cached with IDistributedCache — scenarios below stay green
