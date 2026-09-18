---
spec_id: stock-cache-freshness-106
title: Stock Cache Freshness
status: implemented
created: 2026-09-16
---

# Spec: Stock Cache Freshness (stock-cache-freshness-106)

## Purpose

Ensure stock-bearing client query cache entries are never served stale after a stock mutation, by scoping cache entries to a server-driven store stock version and broadcasting invalidations across tabs. Scope: the client-side POS query-cache versioning (`StockVersionService` client, query cache scoping, BroadcastChannel invalidation). The server-side version store and bump sites are owned by `stock-version-108`.

## Synopsis

Every stock-bearing client cache entry (product lists, catalog, product detail, barcode lookups, top-selling products, store inventory, store products, dashboard stock stats) is keyed under the current store stock version fetched from the API (version entry cached with a 3-second stale time and 10-second absolute expiration). After a stock mutation the client invalidates its cached version, so the next read fetches the new version and old-versioned entries become unreachable. A stock mutation in one tab broadcasts a `stock-changed` event over BroadcastChannel so other tabs of the same browser invalidate immediately, without a round-trip. When the version fetch fails or returns no data, the client falls back to the version `"0"` scope for subsequent cache keys.

## Acceptance criteria

### Requirement: Stock-bearing cache entries invalidated by stock mutations

The client query cache SHALL scope every stock-bearing cache entry (product lists, product catalog, product detail, barcode lookups, top-selling products, store inventory, store products, and dashboard stock stats) by the current store stock version obtained from the API. After a stock mutation (sale, card payment, void, or stock adjustment) is committed, the client SHALL invalidate its cached stock version so the next read uses the new version, making previously cached entries unreachable and forcing a fresh fetch. No stale pre-mutation stock value SHALL be served after a mutation.

#### Scenario: Cashier completes a cash sale

- **WHEN** in a session a cash sale finishes and the store stock version changes
- **THEN** all product list, product search, barcode, product detail, store inventory, and dashboard entries cached under the previous version SHALL be unreachable and the next read SHALL fetch fresh data

#### Scenario: Cashier completes a card payment

- **WHEN** in a session a card payment finishes and the store stock version changes
- **THEN** the stock-bearing cache entries cached under the previous version SHALL be unreachable, and the sales list cache SHALL be cleared

#### Scenario: Cashier voids a sale

- **WHEN** in a session a sale is voided and the store stock version changes
- **THEN** the stock-bearing cache entries cached under the previous version SHALL be unreachable

#### Scenario: Cashier saves a stock adjustment

- **WHEN** in a session a stock adjustment is saved and the store stock version changes
- **THEN** the stock-bearing cache entries cached under the previous version SHALL be unreachable

### Requirement: Stock invalidation propagates across tabs

When a stock mutation completes in one tab of a browser, the POS SHALL broadcast a stock-changed event so that other tabs of the same browser invalidate their cached stock version immediately, without waiting for a round-trip.

#### Scenario: Sale in one tab refreshes another tab

- **WHEN** a cash sale completes in one tab of the browser
- **THEN** other tabs of the same browser SHALL invalidate their cached stock version and SHALL fetch fresh stock on the next stock read

#### Scenario: Stock adjustment in one tab refreshes another tab

- **WHEN** a stock adjustment is saved in one tab of the browser
- **THEN** other tabs of the same browser SHALL invalidate their cached stock version and SHALL fetch fresh stock on the next stock read

#### Scenario: Version fetch failure falls back to the default scope

- **WHEN** the stock version request to the API fails or returns no version data
- **THEN** the client scopes subsequent stock-bearing cache entries under the fallback version `"0"`
- **AND** the next successful version fetch returns to the server-driven version scope

### Verification checklist

- [ ] Stock-bearing cache entries invalidated by stock mutations — scenarios below stay green
- [ ] Stock invalidation propagates across tabs — scenarios below stay green

