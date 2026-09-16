---
spec_id: stock-version-108
title: Stock Version
status: implemented
created: 2026-09-16
---

# Spec: Stock Version (stock-version-108)

## Purpose

Provide a server-driven per-store stock version that changes on every stock or catalog mutation and is exposed to clients so they can scope cache keys and serve only fresh stock data. Scope: the server-side version store (`StockVersionService` over the distributed cache), its bump sites, and the version endpoint. Client-side consumption of the version is owned by `stock-cache-freshness-106`.

## Synopsis

The API maintains one stock version value per store, stored in the distributed cache under a per-store key with a 1-hour sliding window refreshed on every bump; each bump replaces the value with a new unique value. Every committed stock mutation (cash sale, card payment, void, stock adjustment, paid e-commerce order) and every catalog mutation affecting stock-bearing reads (product create/update/delete, store product membership, store product price) bumps the owning store's version. Clients read the current version via `GET /api/stores/{id}/version`; a store whose version entry does not yet exist reports the fallback version `"0"` until its first bump.

## Acceptance criteria

### Requirement: Stock version changes on every stock mutation

The API SHALL maintain a per-store stock version that changes whenever a stock mutation (cash sale, card payment, void, stock adjustment, or e-commerce order) is committed.

#### Scenario: Cash sale bumps the stock version

- **WHEN** a cash sale that deducts stock is committed for a store
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: Card payment bumps the stock version

- **WHEN** a card payment that deducts stock is committed for a store
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: Void restores stock and bumps the version

- **WHEN** a sale is voided for a store and stock is restored
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: Stock adjustment bumps the version

- **WHEN** a stock adjustment is saved for a product of a store
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: E-commerce order bumps the version

- **WHEN** an e-commerce order that consumes stock is committed for a store
- **THEN** the store's stock version SHALL change to a new value

### Requirement: Stock version changes on product catalog mutations

The API SHALL change a store's stock version whenever a product is created, updated, or deleted for that store, when products are added to or removed from the store, or when a store product price changes — because the POS caches product data under stock-bearing keys scoped by this version, and no stale catalog data may be served after such a mutation.

#### Scenario: Product edit bumps the version

- **WHEN** a product's details are updated for a store
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: Product creation or deletion bumps the version

- **WHEN** a product is created or deleted for a store
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: Store product membership change bumps the version

- **WHEN** a product is added to or removed from a store
- **THEN** the store's stock version SHALL change to a new value

#### Scenario: Store product price change bumps the version

- **WHEN** a product's price is changed for a store
- **THEN** the store's stock version SHALL change to a new value

### Requirement: Stock version exposed to clients

The API SHALL expose the current stock version per store through `GET /api/stores/{id}/version` so clients can scope their cache keys.

#### Scenario: Client reads the current stock version

- **WHEN** a client requests `GET /api/stores/{id}/version` for a store
- **THEN** the response SHALL include the store's current stock version

#### Scenario: Version changes after a mutation

- **WHEN** a stock mutation is committed between two requests to `GET /api/stores/{id}/version`
- **THEN** the second response SHALL return a different stock version than the first

#### Scenario: Store without a version entry reports the fallback

- **WHEN** a client requests the stock version of a store whose version entry does not exist in the cache (never bumped, or entry aged out)
- **THEN** the response reports the fallback version `"0"` rather than an error
- **AND** the next committed mutation for that store replaces `"0"` with a new unique version value

#### Scenario: Bump failure degrades tolerantly after the committed mutation

- **WHEN** the version bump fails after a stock mutation has already committed (for example, the cache is temporarily unavailable)
- **THEN** the committed sale/order/adjustment is not rolled back
- **AND** the bump is retried a bounded number of times (two retries) before degrading
- **AND** if the bump still fails, the failure is logged at Error level for alerting and the version remains stale until the entry expires (1 hour TTL) or the next successful bump refreshes it

### Verification checklist

- [ ] Stock version changes on every stock mutation — scenarios below stay green
- [ ] Stock version changes on product catalog mutations — scenarios below stay green
- [ ] Stock version exposed to clients — scenarios below stay green

