---
spec_id: storefront-weight-entry-127
title: Storefront Weight Entry
status: implemented
created: 2026-09-16
---

# Spec: Storefront Weight Entry (storefront-weight-entry-127)

## Purpose

Weigh-and-pay products cannot default to "1": a one-click add would put a fictional whole kilo in the cart. This capability scopes how storefront customers enter quantities for weight-based products: the reusable quantity stepper UI primitive (shared with the cart lines) and the product-card quantity selection modal that replaces one-click add for weight products. Invariants: the stepper is stateless about domain data (stock and cart state stay with the caller); a weight confirmation applies exactly one cart mutation, one local persistence, and at most one server upsert — never an intermediate default-step quantity. Quantity granularity versus the server contract is owned by `server-cart-unit-type-095`; POS-side cashier weight entry is a separate capability (`weight-entry-input-138`).

## Synopsis

A reusable quantity stepper offers +/- controls and a decimal input with configurable step, bounds, and unit label, raising the parsed decimal value through a value-changed event; typed values parse culture-independently and clamp to the configured range at up to two decimals. Pressing "Add" on a weight-based product card opens a quantity selection modal (unit price with unit label, stepper, available stock, estimated subtotal, confirm/cancel); unit products keep one-click add. Confirm applies the entered weight as a single cart merge-or-create mutation with one local persistence and at most one server upsert. Confirm is blocked while the entered quantity exceeds the addable stock (available stock minus in-cart weight), and cancel, backdrop, or Escape close the modal without touching the cart.

## Acceptance criteria

### Requirement: Quantity stepper UI primitive
The storefront SHALL provide a reusable quantity stepper component with increment and decrement controls and a decimal input. The stepper SHALL accept configurable step, maximum, unit label, and minimum values, and SHALL raise a value-changed event with the parsed decimal quantity. The stepper SHALL be stateless with respect to domain data (stock and cart state remain the caller's responsibility).

#### Scenario: Increment with decimal step
- **WHEN** the customer taps "+" on a stepper configured with step 0.1 and value 1.45
- **THEN** the displayed value becomes 1.55 (quantities keep up to two decimals) and the value-changed event carries 1.55

#### Scenario: Value cannot exceed maximum
- **WHEN** the value equals the configured maximum and the customer taps "+"
- **THEN** the value remains at the maximum and the increment is disabled or rejected

#### Scenario: Culture-independent parsing
- **WHEN** the browser locale uses "," as decimal separator and the customer types "1.5"
- **THEN** the parsed quantity is 1.5 (not 15)

### Requirement: Weight-based products open quantity selection on the product card
When a customer presses "Add" on a storefront product card for a weight-based product, the storefront SHALL open a quantity selection modal instead of adding directly. The modal SHALL show the product's unit price with its unit label, a quantity stepper, the available stock, an estimated subtotal for the entered quantity, and confirm/cancel actions. The add SHALL be blocked when the entered quantity exceeds the available stock.

#### Scenario: Customer selects a custom weight
- **WHEN** the customer opens the modal on a weight-based product priced at $10.00/kg, enters 1.5, and confirms
- **THEN** the cart contains a line with quantity 1.5 displayed as "1.5 kg" and a line total of $15.00

#### Scenario: Quantity above available stock is rejected
- **WHEN** the customer enters a weight greater than the available stock (accounting for weight already in the cart) and presses confirm
- **THEN** the modal shows a validation message and the item is not added

#### Scenario: Unit-based products keep one-click add
- **WHEN** the customer presses "Add" on a unit-based product card
- **THEN** the item is added directly with quantity 1 and no modal opens

#### Scenario: Cancel closes without changes
- **WHEN** the customer cancels or dismisses the modal
- **THEN** the cart is unchanged

#### Scenario: Modal for a product already fully in the cart
- **WHEN** the customer opens the modal for a weight-based product whose addable stock is zero (all of it is already in the cart)
- **THEN** the stepper still renders a valid range, the confirm action stays blocked, and the validation error message explains the available quantity

#### Scenario: Unparseable input does not raise a value change
- **WHEN** the customer types text the stepper cannot parse as a decimal (a parse failure, e.g. empty input on commit)
- **THEN** the displayed value reverts to the last committed quantity and no value-changed event is raised

### Requirement: Weight confirmation applies in a single cart mutation
When a customer confirms a weight in the storefront quantity selection modal, the storefront SHALL apply the entered quantity to the cart as a single cart mutation that creates or merges the product line with the confirmed quantity. Each weight confirmation SHALL produce at most one cart server synchronization (upsert), at most one local persistence, and SHALL NOT persist or synchronize an intermediate default-grid quantity (e.g., 0.01 kg) before the confirmed quantity is applied.

#### Scenario: Custom weight on product without existing cart line
- **WHEN** the customer confirms a weight of 1.5 for a weight-based product that has no line in the cart
- **THEN** the cart contains a single line for that product with quantity 1.5, applied in one cart mutation with one server synchronization and one local persistence, and no intermediate 0.01 quantity was persisted or sent to the server

#### Scenario: Custom weight merged into an existing cart line
- **WHEN** the cart already contains a line with quantity 0.5 for the product and the customer confirms an additional weight of 1.5
- **THEN** the resulting cart line quantity is 2.0, applied in one cart mutation with one server synchronization, and the merge delta matches the confirmed weight (consistent with the cart's server-merge invariant)

#### Scenario: Default-grid confirmation remains single mutation
- **WHEN** the customer confirms a weight equal to the default grid quantity (0.01) on a product with no existing cart line
- **THEN** the cart line with quantity 0.01 is created in one cart mutation with one server synchronization and one local persistence

### Verification checklist

- [ ] Quantity stepper UI primitive — scenarios below stay green
- [ ] Weight-based products open quantity selection on the product card — scenarios below stay green
- [ ] Weight confirmation applies in a single cart mutation — scenarios below stay green

