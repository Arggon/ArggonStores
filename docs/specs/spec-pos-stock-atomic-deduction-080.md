---
spec_id: pos-stock-atomic-deduction-080
title: POS Stock Atomic Deduction
status: implemented
created: 2026-09-16
---

# Spec: POS Stock Atomic Deduction (pos-stock-atomic-deduction-080)

## Purpose

Guarantee that POS sale creation and voiding mutate store stock through single-statement atomic database operations inside one transaction, so concurrent sales or voids competing for the same inventory never oversell, never produce negative stock, and fail deterministically with an insufficient-stock validation error.

## Synopsis

POS sale creation deducts each item's store stock with a single conditional database statement (check and decrement in one operation) inside the same transaction that persists the sale and its stock movements. Items are processed in a deterministic order so concurrent multi-item sales cannot deadlock. If any item's deduction affects zero rows because available stock is below the requested quantity, the entire sale fails with an insufficient-stock validation error naming the product and nothing is persisted. Concurrent sales competing for the last unit never both succeed and the persisted stock never goes negative. Voiding a sale restores each item's quantity through an equally atomic increment, in the same transaction as the sale status change and inbound movements. The inventory's optimistic concurrency token remains configured as a backstop for other write paths, but POS deduction correctness does not depend on it.

This spec owns the server-side stock deduction contract; the client-side stock-aware quantity entry it enables is owned by `pos-stock-validation-081`.

## Acceptance criteria

### Requirement: POS sale creation deducts stock through atomic conditional operations

When a POS sale is created for a store, each item's store stock SHALL be deducted through a single atomic conditional database statement in which the availability check and the decrement happen in one operation, executed inside a single transaction that also persists the sale and its stock movements. Items SHALL be processed in a deterministic order so concurrent multi-item sales cannot deadlock. If any item cannot be deducted because available stock is below the requested quantity, the entire sale SHALL fail and nothing SHALL be persisted.

#### Scenario: Sale succeeds when every item deducts

- **WHEN** a POS sale is created and every item's available stock covers the requested quantity at deduction time
- **THEN** the sale SHALL be persisted together with an outbound stock movement per item
- **AND** the deducted stock values SHALL reflect all items of the sale
- **AND** no other store inventory row SHALL be modified

#### Scenario: Insufficient stock on any item fails the whole sale

- **WHEN** any item's atomic deduction affects zero rows because the available stock is below the requested quantity
- **THEN** the sale creation SHALL fail with an insufficient-stock validation error naming the product
- **AND** no sale, no stock movement, and no stock change for any item SHALL be persisted

### Requirement: Concurrent POS sales never oversell the last unit

Concurrent POS sale creations targeting the same store inventory SHALL NOT both succeed on the last available unit: exactly one SHALL succeed, any losing sale SHALL fail deterministically with an insufficient-stock result, and the persisted stock SHALL never be negative.

#### Scenario: Two concurrent sales on the last unit do not oversell

- **WHEN** two POS sales for the same store and product, each requesting the last available unit, are created concurrently against PostgreSQL
- **THEN** exactly one SHALL succeed
- **AND** the other SHALL fail with an insufficient-stock result
- **AND** the persisted stock SHALL be zero (never negative)

#### Scenario: Losing concurrent sale persists nothing

- **WHEN** a POS sale loses the race for the last available unit
- **THEN** no sale record SHALL be created for that request
- **AND** no outbound stock movement SHALL be persisted for that request

### Requirement: POS void restores stock through an atomic operation

When a completed POS sale is voided for a store, each item's quantity SHALL be restored to the store inventory through a single atomic database statement that increments the persisted stock and refreshes the concurrency token, executed inside the same transaction as the sale status change and inbound stock movements. Restoration SHALL NOT depend on a previously read stock value.

#### Scenario: Voided sale restores stock atomically

- **WHEN** a completed store sale is voided
- **THEN** each item's quantity SHALL be added to the persisted store inventory by an atomic database operation
- **AND** an inbound stock movement SHALL be recorded per item within the same transaction

#### Scenario: Concurrent void and sale remain consistent

- **WHEN** a void restoring quantity races with another sale deducting from the same inventory row
- **THEN** both effects SHALL be applied to the persisted stock without losing either update

### Requirement: Optimistic token remains as backstop

The optimistic concurrency token on store inventory SHALL remain configured after this change so that any tracked-entity write path that bypasses the atomic operations still detects concurrent modifications. The correctness of POS stock deduction SHALL NOT depend on it.

#### Scenario: Stock version bumps on POS mutations

- **WHEN** a POS sale is created or a sale is voided
- **THEN** the store stock version SHALL advance so clients observing stock freshness see the mutation

### Verification checklist

- [ ] POS sale creation deducts stock through atomic conditional operations — scenarios below stay green
- [ ] Concurrent POS sales never oversell the last unit — scenarios below stay green
- [ ] POS void restores stock through an atomic operation — scenarios below stay green
- [ ] Optimistic token remains as backstop — scenarios below stay green

