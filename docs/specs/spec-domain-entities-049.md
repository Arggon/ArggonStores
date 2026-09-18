---
spec_id: domain-entities-049
title: Domain Entities
status: implemented
created: 2026-09-16
---

# Spec: Domain Entities (domain-entities-049)

## Purpose

Business rules that live in application services are duplicated by every new caller and can be bypassed by a missed check; this repository pushes them to the entities so the rules hold no matter who calls. Scope: sale lifecycle (totals, completion, voiding), inventory stock operations with a never-negative invariant, e-commerce order state transitions and payment status changes, entity-boundary validation, and the value objects (Price, TaxRate, Quantity, Email, Phone). Invariants: stock is never negative; an invalid mutation always raises a domain exception (`DomainValidationException`, `InsufficientStockException`, `StockConcurrencyException`, `InvalidStatusException`) before any persistence occurs, regardless of the calling service.

## Synopsis

`Sale` computes SubTotal, TaxTotal, Total, and ChangeGiven from its items and payments via entity behavior, rejects insufficient cash tender, and permits voiding only from the Completed state. `StoreInventory` owns DeductStock/RestoreStock and rejects any deduction that would drive stock negative. `EcommerceOrder` enforces its status state machine (Draft → PendingPayment → Paid → Fulfilled, plus Cancelled/Failed from eligible states) via `TransitionTo`; every order is always associated with exactly one store (orders are store-scoped at creation), and transitioning to Paid sets the payment status to Paid. Value objects (Price, TaxRate, Quantity, Email, Phone) validate at construction and reject invalid data with a domain validation exception. Application services delegate every mutation to these entity methods and never raise `InvalidOperationException` for domain validation failures.

## Acceptance criteria

### Requirement: Sale totals are computed by the entity

The Sale SHALL compute SubTotal, TaxTotal, Total and ChangeGiven from its items and payment details through entity behavior (CalculateTotals) instead of being assembled by the application service. Line totals SHALL be computed per item from unit price and quantity, tax SHALL be computed per item from the product tax rate, money SHALL be rounded consistently, and the sale total SHALL equal subtotal plus tax total. The change SHALL equal cash tendered minus the total. A cash payment with tendered amount below the total SHALL be rejected by the entity.

#### Scenario: Totals computed from items

- **WHEN** a sale is calculated from items with unit prices, quantities and tax rates
- **THEN** the line totals, subtotal, tax total, total and change are computed by the entity and are mutually consistent

#### Scenario: Cash tendered is insufficient

- **WHEN** a cash sale is completed with cash tendered below the sale total
- **THEN** the entity SHALL reject the completion with a domain validation error

#### Scenario: Change is computed for cash payments

- **WHEN** a cash sale is completed with cash tendered above the sale total
- **THEN** the change SHALL equal the tendered amount minus the total, rounded consistently

### Requirement: Sale voiding is guarded by the entity

The Sale SHALL expose a Void operation that transitions the sale from Completed to Voided. Voiding a sale that is not Completed SHALL be rejected by the entity. The application service SHALL call the entity's Void operation instead of mutating the status directly.

#### Scenario: Completed sale can be voided

- **WHEN** a Completed sale is voided
- **THEN** the sale status SHALL become Voided

#### Scenario: Non-completed sale cannot be voided

- **WHEN** a sale that is not Completed is voided
- **THEN** the entity SHALL reject the void with a domain validation error and the status SHALL remain unchanged

### Requirement: Inventory stock never goes negative

The StoreInventory SHALL expose DeductStock and RestoreStock operations. Deducting more than the available stock SHALL be rejected by the entity, and the stock SHALL never be negative after any operation. Restoring stock SHALL add the quantity back to the available stock. The application services (POS sale, order fulfillment, order cancellation) SHALL delegate stock mutation to the entity.

#### Scenario: Deduct within available stock

- **WHEN** stock is deducted by a quantity not exceeding the available stock
- **THEN** the stock SHALL be reduced by that quantity

#### Scenario: Deduct beyond available stock is rejected

- **WHEN** stock is deducted by a quantity exceeding the available stock
- **THEN** the entity SHALL reject the deduction with a domain validation error and the stock SHALL remain unchanged

#### Scenario: Stock is restored on returns and cancellations

- **WHEN** stock is restored by a quantity
- **THEN** the available stock SHALL be increased by that quantity

### Requirement: E-commerce order state machine is enforced by the entity

The EcommerceOrder SHALL expose a TransitionTo operation that validates every status change against the allowed transitions (Draft to PendingPayment to Paid to Fulfilled, plus Cancelled and Failed from the eligible states). Invalid transitions SHALL be rejected by the entity. A Paid order SHALL NOT be moved to a non-paid payment status, and a Cancelled or Fulfilled order SHALL NOT accept payment status changes. An EcommerceOrder SHALL always be associated with exactly one store — orders are store-scoped at creation — and transitioning to Paid SHALL set the payment status to Paid.

#### Scenario: Valid order transition is applied

- **WHEN** an order in PendingPayment is transitioned to Paid
- **THEN** the order status SHALL become Paid and the payment status SHALL become Paid

#### Scenario: Invalid order transition is rejected

- **WHEN** an order in Draft is transitioned directly to Fulfilled
- **THEN** the entity SHALL reject the transition with a domain validation error and the status SHALL remain unchanged

#### Scenario: Paid order cannot revert to a non-paid status

- **WHEN** a Paid order is transitioned to a non-paid payment status
- **THEN** the entity SHALL reject the change with a domain validation error

### Requirement: Every order is store-scoped

An EcommerceOrder SHALL always carry exactly one store identifier, resolved from the active storefront store at checkout; the identifier SHALL be non-nullable on the entity and in persistence. All order payment, receipt, sale, and stock flows SHALL operate against that store.

#### Scenario: Order is created with its store

- **WHEN** an order is created through storefront checkout against a resolved store
- **THEN** the persisted order SHALL carry that store's identifier as a required value

### Requirement: Domain invariants are enforced at the entity boundary

Entities SHALL enforce their invariants on every mutation and SHALL raise the dedicated domain exception (e.g., `DomainValidationException`, `InsufficientStockException`, `InvalidStatusException`) before any persistence occurs. Application services SHALL delegate to entity methods before persisting and SHALL NOT throw `InvalidOperationException` for domain validation. Domain validation SHALL NOT depend on the application service calling sequence.

#### Scenario: Invariant enforced without the service layer

- **WHEN** an entity mutation violates an invariant, regardless of which caller invokes it
- **THEN** the entity SHALL throw the domain validation exception itself before the change is persisted

#### Scenario: Services delegate domain validation

- **WHEN** an application service performs an operation on an entity (sale creation, void, stock deduction, order transition)
- **THEN** the service SHALL call the entity method and the entity SHALL be the only place that raises the domain validation error

### Requirement: Value objects validate their data

Price, TaxRate, Quantity, Email and Phone SHALL be value objects that validate their data at construction: Price SHALL be greater than zero, TaxRate SHALL be within the valid range, Quantity SHALL be greater than zero, Email SHALL conform to a valid email format, and Phone SHALL conform to a valid phone format. Invalid values SHALL be rejected with a domain validation exception.

#### Scenario: Price accepts positive values only

- **WHEN** a Price is created with zero or a negative amount
- **THEN** the Price SHALL be rejected with a domain validation error

#### Scenario: TaxRate is constrained to a valid range

- **WHEN** a TaxRate is created outside the valid range
- **THEN** the TaxRate SHALL be rejected with a domain validation error

#### Scenario: Quantity accepts positive values only

- **WHEN** a Quantity is created with zero or a negative amount
- **THEN** the Quantity SHALL be rejected with a domain validation error

#### Scenario: Email validates format

- **WHEN** an Email is created with an invalid format
- **THEN** the Email SHALL be rejected with a domain validation error

#### Scenario: Phone validates format

- **WHEN** a Phone is created with an invalid format
- **THEN** the Phone SHALL be rejected with a domain validation error

### Verification checklist

- [ ] Sale totals are computed by the entity — unit tests compute totals/change from seeded items and assert an insufficient-cash completion raises a domain exception
- [ ] Sale voiding is guarded by the entity — voiding a Completed sale transitions to Voided; voiding any other status raises and leaves the status unchanged
- [ ] Inventory stock never goes negative — deduct to exactly zero succeeds; deduct below zero raises and leaves stock unchanged; restore adds the quantity back
- [ ] E-commerce order state machine is enforced by the entity — each allowed transition applies (Paid also sets payment status); each disallowed transition raises and leaves the status unchanged
- [ ] Every order is store-scoped — an order created through checkout persists with the resolved store's identifier (required column)
- [ ] Domain invariants are enforced at the entity boundary — calling entity methods directly (no service) still raises the domain exceptions; no service throws `InvalidOperationException` for domain validation
- [ ] Value objects validate their data — constructing each value object with an out-of-range/malformed value raises; valid values construct

*Migrated from `openspec/specs/domain-entities/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
