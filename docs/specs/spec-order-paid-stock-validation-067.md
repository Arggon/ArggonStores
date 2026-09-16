---
spec_id: order-paid-stock-validation-067
title: Order Paid Stock Validation
status: implemented
created: 2026-09-16
---

# Spec: Order Paid Stock Validation (order-paid-stock-validation-067)

## Purpose

Define server-side stock validation for the e-commerce order-to-`Paid` flow: stock is validated BEFORE the order transitions to `Paid`, a rejected transition leaves the order in its original status, and inventory is fetched once per item set and mutated through the domain entity.

## Design

Migrated verbatim from `openspec/specs/order-paid-stock-validation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`order-paid-stock-validation` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Stock validation precedes Paid transition

When the order status is updated to `Paid` on an order that is not already `Paid`, the system SHALL validate that sufficient stock exists for every order item **before** transitioning the order to `Paid`. If any item lacks sufficient stock, the operation SHALL fail with a domain validation error and the order SHALL remain in its original status (e.g. `PendingPayment`), with no stock deducted and no sale created.

#### Scenario: Insufficient stock leaves order unchanged

- **WHEN** an order in `PendingPayment` is updated to `Paid` and at least one item's stock is below the ordered quantity
- **THEN** the operation SHALL throw a domain validation error indicating insufficient stock
- **AND** the order SHALL remain in `PendingPayment`
- **AND** no stock SHALL be deducted for any item
- **AND** no sale SHALL be created

#### Scenario: Sufficient stock transitions order to Paid

- **WHEN** an order in `PendingPayment` is updated to `Paid` and all items have sufficient stock
- **THEN** the order SHALL transition to `Paid` with payment status `Paid`
- **AND** stock SHALL be deducted for each item through the domain entity
- **AND** a sale SHALL be created from the order

#### Scenario: Already-paid orders skip validation

- **WHEN** an order already in `Paid` is updated to a status other than `Paid`
- **THEN** the operation SHALL NOT run the stock validation or stock deduction

### Requirement: Single batch inventory fetch for the Paid path

The `Paid` transition SHALL load the store inventory for all order items in a single batch lookup instead of one lookup per item, and SHALL validate stock sufficiency against that loaded inventory. The stock deduction SHALL be performed as an atomic conditional operation at the database so the resulting stock is never negative.

#### Scenario: Inventory fetched once for all items

- **WHEN** an order with multiple items is updated to `Paid`
- **THEN** the store inventory for all order items SHALL be fetched in a single batch call
- **AND** stock sufficiency SHALL be validated against that loaded inventory

#### Scenario: Deduction never makes stock negative

- **WHEN** stock is deducted for order items during the `Paid` transition
- **THEN** the deduction SHALL be an atomic conditional operation guarded by the available stock so the resulting stock is never negative

### Requirement: No persistence on a rejected transition

When the `Paid` transition is rejected due to insufficient stock, the system SHALL NOT persist any changes: no stock changes, no sale, and no order status update SHALL be saved.

#### Scenario: Rejected transition saves nothing

- **WHEN** the `Paid` transition fails stock validation
- **THEN** the unit of work SHALL NOT be saved
- **AND** no stock movement or sale record SHALL be persisted

### Requirement: Atomic stock deduction prevents overselling under concurrency

When an order transitions to `Paid` and deducts store stock, the deduction SHALL be an atomic conditional operation in which the availability check and the decrement happen in a single database statement. Concurrent transitions targeting the same store inventory SHALL NOT both succeed on the last available unit: exactly one SHALL succeed, any losing transition SHALL fail with an insufficient-stock result, and the persisted stock SHALL never go negative.

#### Scenario: Two concurrent Paid transitions on the last unit do not oversell

- **WHEN** two orders for the same store and product, each requesting the last available unit, transition to `Paid` concurrently
- **THEN** exactly one SHALL succeed
- **AND** the other SHALL fail with an insufficient-stock result
- **AND** the persisted stock SHALL be zero (never negative)

#### Scenario: Losing concurrent transition persists nothing

- **WHEN** a `Paid` transition loses the race for the last available unit
- **THEN** no stock change SHALL be persisted for that transition
- **AND** no sale SHALL be created for that transition
- **AND** the order SHALL remain in its original status

#### Scenario: Insufficient stock on atomic deduction rejects the transition

- **WHEN** the atomic deduction affects zero rows because the available stock is below the ordered quantity
- **THEN** the `Paid` transition SHALL fail with an insufficient-stock result
- **AND** the order SHALL remain in its original status

### Verification checklist

- [ ] Stock validation precedes Paid transition — scenarios below stay green
- [ ] Single batch inventory fetch for the Paid path — scenarios below stay green
- [ ] No persistence on a rejected transition — scenarios below stay green
- [ ] Atomic stock deduction prevents overselling under concurrency — scenarios below stay green

