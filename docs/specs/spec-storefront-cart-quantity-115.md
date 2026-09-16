---
spec_id: storefront-cart-quantity-115
title: Storefront Cart Quantity
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Quantity (storefront-cart-quantity-115)

## Purpose

# storefront-cart-quantity Specification

Governs how the storefront cart handles line quantities: fractional (weight-based) and whole-number (unit-based) quantities, exact totals, decimal synchronization with the server cart, local persistence, and checkout payload accuracy.

## Design

Migrated verbatim from `openspec/specs/storefront-cart-quantity/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-cart-quantity` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Fractional quantities for weight-based products
The storefront cart SHALL support fractional line quantities for weight-based products. When a weight-based product is added to the cart without a customer-entered weight, the initial quantity SHALL be 0.1 (kg), and quantity changes SHALL step by 0.1. Unit-based products SHALL continue to use whole-number quantities stepping by 1.

#### Scenario: Add weight-based product
- **WHEN** a customer adds a weight-based product to the storefront cart
- **THEN** the cart contains a line for that product with quantity 0.1, displayed as "0.1 kg", and the line total equals quantity × unit price

#### Scenario: Increment weight-based line
- **WHEN** the customer increments the quantity of a weight-based cart line
- **THEN** the quantity increases by 0.1 (e.g. 0.1 → 0.2 → 0.3)

#### Scenario: Unit-based product unchanged
- **WHEN** a customer adds or increments a unit-based product in the storefront cart
- **THEN** the quantity steps by 1 and displays as a whole number (e.g. "x3")

### Requirement: Cart totals reflect exact quantities
The storefront cart subtotal and per-line totals SHALL be computed from the exact decimal quantity of each line, so the displayed total matches the quantity shown and the amount later charged at checkout.

#### Scenario: Total matches weight
- **WHEN** a weight-based product priced at $10.00/kg has quantity 1.5 in the cart
- **THEN** the line total shows $15.00 and the cart subtotal includes $15.00

### Requirement: Decimal quantities synced with server cart
When the storefront cart is synchronized with the server cart, quantities SHALL be sent, received, merged, and reconciled as decimal values without truncation. Conflict resolution between a local cart and a server cart SHALL preserve fractional quantities on both sides. The server SHALL validate quantity granularity per product unit type (whole numbers for unit-based products, at most 2 decimal places for weight-based products) and reject invalid lines.

#### Scenario: Merge server cart with fractional line
- **WHEN** the server cart contains a weight-based line with quantity 1.5 and the local cart has no conflicting line
- **THEN** the storefront cart restores that line with quantity 1.5 exactly, and totals are computed from 1.5 (display follows the line's known unit type; server-sourced lines without unit type are displayed with whole-number formatting)

#### Scenario: Conflict merge accumulates fractions
- **WHEN** the same weight-based product exists locally with quantity 0.5 and on the server with quantity 1.0
- **THEN** the merged line quantity is 1.5

#### Scenario: Server accepts weight quantities up to 2 decimal places
- **WHEN** a cart update is sent with a weight-based quantity having at most 2 decimal places (e.g. 1.75, 0.05, 1.5)
- **THEN** the server accepts the line and the server cart stores the exact quantity

#### Scenario: Server rejects invalid granularity
- **WHEN** a cart update is sent with a fractional quantity on a unit-based product or a weight-based quantity with more than 2 decimal places (e.g. 0.001 or 1.735)
- **THEN** the server rejects the line with a validation error

### Requirement: Fractional quantities persist across sessions
When the storefront cart is persisted locally and restored (e.g. after page reload or re-login), fractional line quantities SHALL be restored exactly as saved. Locally persisted lines with invalid quantities (zero or negative) SHALL be discarded on restore.

#### Scenario: Reload restores fractions
- **WHEN** a cart with a weight-based line of quantity 0.5 is saved locally and the page is reloaded
- **THEN** the restored cart shows that line with quantity 0.5

### Requirement: Checkout sends exact quantities
The checkout process SHALL send each cart line's exact decimal quantity to the server, and receipts SHALL display quantities formatted per the product's unit type (e.g. "1.5 kg" for weight, whole number for units).

#### Scenario: Checkout payload quantity
- **WHEN** a customer checks out with a weight-based line of quantity 1.5
- **THEN** the checkout request for that line carries quantity 1.5

### Requirement: Customers can edit cart line quantities in the storefront
The storefront cart SHALL allow the customer to edit the quantity of each cart line using increment/decrement controls and an editable decimal input. Weight-based lines SHALL use a 0.1 step for both the input and the increment/decrement buttons; unit-based lines SHALL step by 1. Quantities SHALL be capped at available stock.

#### Scenario: Edit a weight line via buttons
- **WHEN** the customer presses "+" on a weight-based cart line with quantity 0.5
- **THEN** the quantity becomes 0.6 and the line total and cart subtotal update accordingly

#### Scenario: Edit a weight line via the input
- **WHEN** the customer types "1.75" into the quantity input of a weight-based line with sufficient stock
- **THEN** the line quantity becomes 1.75, displayed as "1.75 kg", and totals are recomputed

#### Scenario: Quantity is capped at available stock
- **WHEN** the customer enters a quantity greater than the available stock for the product
- **THEN** the quantity is clamped to the available stock (and the line is removed if the result is zero)

#### Scenario: Quantity reduced to zero removes the line
- **WHEN** the customer sets a line's quantity to zero
- **THEN** the line is removed from the cart

### Requirement: Server-sourced cart lines display their unit type
Weight-based cart lines restored from the server SHALL display with weight formatting and unit labels, not whole-number formatting. The server cart synchronization SHALL carry the product unit type so restored lines keep their unit type.

#### Scenario: Weight line restored from the server
- **WHEN** the storefront restores a cart containing a weight-based line with quantity 1.5
- **THEN** the line displays as "1.5 kg" and its stepper uses weight steps

### Requirement: Quantity edits survive server synchronization
Edited quantities SHALL be synchronized with the server cart as decimal values and SHALL survive cart merges without truncation or duplication, preserving the existing conflict-resolution behavior (a merge of the same product accumulates quantities).

#### Scenario: Edited quantity persists after merge
- **WHEN** the customer edits a weight line to 1.75 and the cart later synchronizes with the server with no conflicting server line
- **THEN** the line remains at 1.75 after synchronization

#### Scenario: Conflict merge still accumulates
- **WHEN** a local weight line of 0.5 is merged with a server line of 1.0 for the same product
- **THEN** the merged quantity is 1.5

### Verification checklist

- [ ] Fractional quantities for weight-based products — scenarios below stay green
- [ ] Cart totals reflect exact quantities — scenarios below stay green
- [ ] Decimal quantities synced with server cart — scenarios below stay green
- [ ] Fractional quantities persist across sessions — scenarios below stay green
- [ ] Checkout sends exact quantities — scenarios below stay green
- [ ] Customers can edit cart line quantities in the storefront — scenarios below stay green
- [ ] Server-sourced cart lines display their unit type — scenarios below stay green
- [ ] Quantity edits survive server synchronization — scenarios below stay green

