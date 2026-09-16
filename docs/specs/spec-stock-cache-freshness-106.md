---
spec_id: stock-cache-freshness-106
title: Stock Cache Freshness
status: implemented
created: 2026-09-16
---

# Spec: Stock Cache Freshness (stock-cache-freshness-106)

## Purpose

Ensure stock-bearing client query cache entries are never served stale after a stock mutation, by scoping cache entries to a server-driven store stock version and broadcasting invalidations across tabs.

## Design

Migrated verbatim from `openspec/specs/stock-cache-freshness/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`stock-cache-freshness` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Verification checklist

- [ ] Stock-bearing cache entries invalidated by stock mutations — scenarios below stay green
- [ ] Stock invalidation propagates across tabs — scenarios below stay green

