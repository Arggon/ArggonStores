---
spec_id: storefront-cart-quantity-115
title: Storefront Cart Quantity
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Quantity (storefront-cart-quantity-115)

## Purpose

A grocery cart mixes unit products ("3 bottles") and weigh-and-pay products ("1.5 kg of cheese"); treating both as integers silently distorts what the customer is charged. This capability scopes how the storefront cart handles line quantities: fractional (weight-based) and whole-number (unit-based) stepping, exact decimal totals, lossless decimal synchronization with the server cart, local persistence across sessions, and checkout payload accuracy. Invariants: quantities are decimals end to end (never truncated, rounded, or duplicated by merges); server-side quantity-granularity validation is owned by `server-cart-unit-type-095` and cart upsert atomicity/concurrency by `cart-upsert-optimistic-concurrency-024`; the storefront honors those contracts and surfaces rejections per `storefront-cart-sync-feedback-117`.

## Synopsis

Weight-based cart lines carry decimal quantities of up to 2 decimal places (the canonical 0.01 kg grid, owned by `server-cart-unit-type-095`); the line steppers' +/- controls step in 0.1 kg convenience increments while typed entry accepts the full 0.01 grid; unit-based lines step by 1. Line totals and the cart subtotal are computed from the exact decimal quantity, matching what checkout later charges. Quantities persist locally and restore exactly as saved, with corrupted persisted lines (zero or negative quantity) discarded on load. Cart synchronization sends, receives, and merges quantities as decimals without truncation, and server-sourced lines keep the unit type carried by the server cart so weight lines display with weight formatting. Quantities that bypass the stepping controls are snapped onto the canonical grid (0.01 kg for weight) when the cart synchronizes, so the server's granularity validation (`server-cart-unit-type-095`) only fires as a fallback. Checkout sends each line's exact decimal quantity to the server.

## Acceptance criteria

### Requirement: Fractional quantities for weight-based products
The storefront cart SHALL support fractional line quantities for weight-based products with up to 2 decimal places. When a weight-based product is added to the cart without a customer-entered weight, the initial quantity SHALL be the canonical grid minimum 0.01 (kg), the line steppers' +/- controls SHALL step by 0.1, and typed entry SHALL accept any quantity on the 0.01 grid. Unit-based products SHALL continue to use whole-number quantities stepping by 1.

#### Scenario: Add weight-based product
- **WHEN** a customer adds a weight-based product to the storefront cart
- **THEN** the cart contains a line for that product with quantity 0.01, displayed as "0.01 kg", and the line total equals quantity × unit price

#### Scenario: Increment weight-based line
- **WHEN** the customer presses "+" on a weight-based cart line
- **THEN** the quantity increases by the 0.1 button increment (e.g. 0.5 → 0.6)

#### Scenario: Unit-based product unchanged
- **WHEN** a customer adds or increments a unit-based product in the storefront cart
- **THEN** the quantity steps by 1 and displays as a whole number (e.g. "x3")

### Requirement: Cart totals reflect exact quantities
The storefront cart subtotal and per-line totals SHALL be computed from the exact decimal quantity of each line, so the displayed total matches the quantity shown and the amount later charged at checkout.

#### Scenario: Total matches weight
- **WHEN** a weight-based product priced at $10.00/kg has quantity 1.5 in the cart
- **THEN** the line total shows $15.00 and the cart subtotal includes $15.00

### Requirement: Decimal quantities synced with server cart
When the storefront cart is synchronized with the server cart, quantities SHALL be sent, received, merged, and reconciled as decimal values without truncation. Conflict resolution between a local cart and a server cart SHALL preserve fractional quantities on both sides. Server-side granularity rules (whole numbers for unit-based products, at most 2 decimal places for weight-based products) and their rejection semantics are owned by `server-cart-unit-type-095`; the storefront SHALL surface a server rejection through the per-line sync feedback of `storefront-cart-sync-feedback-117` instead of dropping it.

#### Scenario: Merge server cart with fractional line
- **WHEN** the server cart contains a weight-based line with quantity 1.5 and the local cart has no conflicting line
- **THEN** the storefront cart restores that line with quantity 1.5 exactly, and totals are computed from 1.5 (display follows the line's known unit type; server-sourced lines without unit type are displayed with whole-number formatting)

#### Scenario: Conflict merge accumulates fractions
- **WHEN** the same weight-based product exists locally with quantity 0.5 and on the server with quantity 1.0
- **THEN** the merged line quantity is 1.5

#### Scenario: Server granularity rejection is surfaced, not swallowed
- **WHEN** the server rejects a cart line for invalid quantity granularity per `server-cart-unit-type-095`
- **THEN** the storefront cart displays the per-line sync error with recovery actions per `storefront-cart-sync-feedback-117`

### Requirement: Off-grid quantities snap before synchronization
Quantities that enter the cart without passing a stepping control (locally persisted lines restored on load, or non-stepper entry paths) SHALL be snapped to the canonical grid for the line's unit type (`CartItem.QuantityGridFor`, owned by `server-cart-unit-type-095`) at the start of each server-cart synchronization, using the shared away-from-zero rounding, so the upsert carries a quantity the server accepts instead of burning a round trip on a certain granularity rejection. A quantity that would snap to zero (below half the grid unit, i.e. below 0.005 kg for weight) SHALL remove the line instead of syncing it. On-grid quantities (including two-decimal weights like 1.55) SHALL sync unchanged, and the server's validation SHALL remain authoritative for anything still rejected (e.g. an off-grid stock snapshot); a server rejection keeps surfacing through `storefront-cart-sync-feedback-117`.

#### Scenario: Persisted off-grid weight line syncs snapped
- **WHEN** a weight-based line with quantity 1.555 (three decimal places, off the 0.01 kg grid) is restored from local persistence and the cart next synchronizes
- **THEN** the synchronization payload and the line both carry 1.6

#### Scenario: Two-decimal weight line syncs unchanged
- **WHEN** a weight-based line with quantity 1.55 (on the 0.01 kg grid) is restored from local persistence and the cart next synchronizes
- **THEN** the synchronization payload carries exactly 1.55

#### Scenario: On-grid line syncs unchanged
- **WHEN** a weight-based line with quantity 0.5 is restored from local persistence and the cart next synchronizes
- **THEN** the synchronization payload carries exactly 0.5

#### Scenario: Sub-grid line is dropped instead of synced
- **WHEN** a weight-based line with quantity 0.004 (below half the grid unit) is restored from local persistence and the cart next synchronizes
- **THEN** the line is removed locally and no upsert carries it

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
The storefront cart SHALL allow the customer to edit the quantity of each cart line using increment/decrement controls and an editable decimal input. Weight-based lines SHALL accept typed input on the 0.01 kg grid (up to 2 decimal places) while the increment/decrement buttons step by 0.1 as a convenience; unit-based lines SHALL step by 1. Quantities SHALL be capped at available stock.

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
- [ ] Off-step quantities snap before synchronization — scenarios below stay green
- [ ] Fractional quantities persist across sessions — scenarios below stay green
- [ ] Checkout sends exact quantities — scenarios below stay green
- [ ] Customers can edit cart line quantities in the storefront — scenarios below stay green
- [ ] Server-sourced cart lines display their unit type — scenarios below stay green
- [ ] Quantity edits survive server synchronization — scenarios below stay green

