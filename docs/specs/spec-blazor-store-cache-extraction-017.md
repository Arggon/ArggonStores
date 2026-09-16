---
spec_id: blazor-store-cache-extraction-017
title: Blazor Store Cache Extraction
status: implemented
created: 2026-09-16
---

# Spec: Blazor Store Cache Extraction (blazor-store-cache-extraction-017)

## Purpose

# blazor-store-cache-extraction Specification

Extract the shared cache and stock-version coordination logic that was duplicated across every mutating and reading method in the old `StoreService` into a centralized `StoreCacheService`, making it reusable by all 5 new service implementations.

## Design

Migrated verbatim from `openspec/specs/blazor-store-cache-extraction/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`blazor-store-cache-extraction` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: StoreCacheService exists
A new `StoreCacheService` class SHALL exist in `Services/` providing centralized cache management for store-related operations. It SHALL encapsulate calls to `IQueryCacheService`, `IStockVersionService`, and `IBroadcastChannelService`.

#### Scenario: StoreCacheService is injectable
- **WHEN** inspecting `Services/StoreCacheService.cs`
- **THEN** it SHALL have a public constructor accepting `IQueryCacheService`, `IStockVersionService`, and `IBroadcastChannelService`
- **AND** it SHALL be registered in DI as `AddScoped<StoreCacheService>()`

### Requirement: StoreCacheService provides fetch-with-cache
`StoreCacheService` SHALL expose a `GetOrFetchAsync<T>` method that delegates to `IQueryCacheService.GetOrFetchAsync<T>`, accepting a cache key, fetch function, and `QueryOptions`.

#### Scenario: Fetch-with-cache delegates to QueryCacheService
- **WHEN** `StoreCacheService.GetOrFetchAsync` is called with a cache key, fetch function, and options
- **THEN** it SHALL call `IQueryCacheService.GetOrFetchAsync` with the same parameters
- **AND** it SHALL return the same `QueryResult<T>` result

### Requirement: StoreCacheService provides cache invalidation
`StoreCacheService` SHALL expose `InvalidateByPrefix(string prefix)` and `Remove(string key)` methods that delegate to `IQueryCacheService`.

#### Scenario: Invalidation delegates to QueryCacheService
- **WHEN** `StoreCacheService.InvalidateByPrefix` is called with a prefix
- **THEN** it SHALL call `IQueryCacheService.InvalidateByPrefix` with the same prefix

### Requirement: StoreCacheService provides stock-version-aware cache key generation
`StoreCacheService` SHALL expose a `GetStockVersionedKeyAsync(string baseKey, Guid storeId)` method that fetches the current stock version from `IStockVersionService` and appends it to the base key.

#### Scenario: Stock-versioned key includes version
- **WHEN** `StoreCacheService.GetStockVersionedKeyAsync` is called with base key `"store-products"` and a store ID
- **THEN** it SHALL return a key string combining the base key with the current stock version from `IStockVersionService.GetAsync`

### Requirement: StoreCacheService provides stock mutation broadcast
`StoreCacheService` SHALL expose an `InvalidateStockAsync(Guid storeId)` method that calls `IStockVersionService.Invalidate(storeId)` and then broadcasts a `"stock-changed"` message via `IBroadcastChannelService.PostMessageAsync`.

#### Scenario: Stock invalidation invalidates version and broadcasts
- **WHEN** `StoreCacheService.InvalidateStockAsync` is called with a store ID
- **THEN** it SHALL call `IStockVersionService.Invalidate` with the same store ID
- **AND** it SHALL call `IBroadcastChannelService.PostMessageAsync` with `"stock-changed"`

### Requirement: New service implementations use StoreCacheService
Each of the 5 new service implementations (`StoreCrudService`, `StoreProductClientService`, `StoreInventoryClientService`, `StorePricingClientService`, `MarketplaceClientService`) SHALL accept `StoreCacheService` as a constructor dependency and use it for all cache and stock-version operations instead of directly depending on `IQueryCacheService`, `IStockVersionService`, and `IBroadcastChannelService`.

#### Scenario: StoreCrudService uses StoreCacheService
- **WHEN** inspecting `StoreCrudService` constructor
- **THEN** it SHALL accept `StoreCacheService` and `IApiClient`
- **AND** it SHALL NOT directly inject `IQueryCacheService`, `IStockVersionService`, or `IBroadcastChannelService`

#### Scenario: StoreProductClientService uses StoreCacheService
- **WHEN** inspecting `StoreProductClientService` constructor
- **THEN** it SHALL accept `StoreCacheService` and `IApiClient`

#### Scenario: StoreInventoryClientService uses StoreCacheService
- **WHEN** inspecting `StoreInventoryClientService` constructor
- **THEN** it SHALL accept `StoreCacheService` and `IApiClient`

#### Scenario: StorePricingClientService uses StoreCacheService
- **WHEN** inspecting `StorePricingClientService` constructor
- **THEN** it SHALL accept `StoreCacheService` and `IApiClient`

#### Scenario: MarketplaceClientService uses StoreCacheService
- **WHEN** inspecting `MarketplaceClientService` constructor
- **THEN** it SHALL accept `StoreCacheService` and `IApiClient`

### Verification checklist

- [ ] StoreCacheService exists — scenarios below stay green
- [ ] StoreCacheService provides fetch-with-cache — scenarios below stay green
- [ ] StoreCacheService provides cache invalidation — scenarios below stay green
- [ ] StoreCacheService provides stock-version-aware cache key generation — scenarios below stay green
- [ ] StoreCacheService provides stock mutation broadcast — scenarios below stay green
- [ ] New service implementations use StoreCacheService — scenarios below stay green

