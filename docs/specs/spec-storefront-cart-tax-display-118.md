---
spec_id: storefront-cart-tax-display-118
title: Storefront Cart Tax Display
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Tax Display (storefront-cart-tax-display-118)

## Purpose

# storefront-cart-tax-display Specification

The storefront cart summary displays the tax total computed by summing tax per cart item, so customers always see an accurate tax amount even when products carry different tax rates, labeled without asserting any fixed tax percentage.

## Design

Migrated verbatim from `openspec/specs/storefront-cart-tax-display/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-cart-tax-display` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Cart summary tax label reflects per-product taxation
The storefront cart summary SHALL display the tax amount computed by summing tax per cart item, and the tax label SHALL NOT assert a fixed tax percentage.

#### Scenario: Cart with mixed tax rates
- **WHEN** the cart contains products with different tax rates (e.g., 13% and 21%)
- **THEN** the cart summary shows the correct summed tax amount and a generic tax label ("IVA") without any fixed percentage

#### Scenario: Cart with a single uniform tax rate
- **WHEN** all products in the cart share the same tax rate
- **THEN** the tax amount shown equals the per-product tax sum for that rate

### Verification checklist

- [ ] Cart summary tax label reflects per-product taxation — scenarios below stay green

