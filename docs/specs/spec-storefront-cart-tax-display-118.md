---
spec_id: storefront-cart-tax-display-118
title: Storefront Cart Tax Display
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Tax Display (storefront-cart-tax-display-118)

## Purpose

Argentina's tax law varies by product category, so a cart-level tax figure computed from one flat percentage would misstate what the customer owes. This capability scopes the storefront cart summary's tax row: the displayed tax total is the sum of tax computed per cart item (unit price × quantity × the item's own tax rate), and the label asserts no fixed percentage. Invariant: the displayed amount matches the total later charged at checkout.

## Synopsis

The storefront cart summary shows a tax row labeled generically ("IVA") with no fixed percentage in the label. The tax amount equals the sum over cart lines of unit price × quantity × the line's own tax rate, so mixed-rate carts display the correct combined tax. The summary also shows the subtotal (pre-tax) and the grand total (subtotal + tax) consistently with that per-item computation.

## Acceptance criteria

### Requirement: Cart summary tax label reflects per-product taxation
The storefront cart summary SHALL display the tax amount computed by summing tax per cart item, and the tax label SHALL NOT assert a fixed tax percentage.

#### Scenario: Cart with mixed tax rates
- **WHEN** the cart contains products with different tax rates (e.g., 13% and 21%)
- **THEN** the cart summary shows the correct summed tax amount and a generic tax label ("IVA") without any fixed percentage

#### Scenario: Cart with a single uniform tax rate
- **WHEN** all products in the cart share the same tax rate
- **THEN** the tax amount shown equals the per-product tax sum for that rate

#### Scenario: Corrupted persisted line is discarded before the tax sum
- **GIVEN** the locally stored cart contains a corrupted line (zero or negative quantity, or a negative price) alongside valid lines
- **WHEN** the cart is loaded from storage
- **THEN** the corrupted line is dropped instead of being loaded, guarding the tax total against a storage error, and the displayed tax sums only the valid lines

#### Scenario: Line without a tax rate contributes zero tax
- **WHEN** the cart contains a line whose tax rate is missing or zero (e.g. a server-restored line stored without a rate)
- **THEN** that line contributes zero to the displayed tax total and the rest of the lines' tax is summed unchanged

#### Scenario: Cart empties and the tax row resets
- **WHEN** the last cart line is removed or the cart is cleared
- **THEN** the displayed tax total is zero alongside an empty cart

### Verification checklist

- [ ] Cart summary tax label reflects per-product taxation — scenarios below stay green

