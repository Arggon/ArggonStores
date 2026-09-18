---
spec_id: cart-weight-merge-025
title: Cart Weight Merge
status: implemented
created: 2026-09-16
---

# Spec: Cart Weight Merge (cart-weight-merge-025)

## Purpose

Define the cart consolidation of weighable products (`UnitType == "Weight"`) that are added repeatedly: the weights are summed into a single line and the total is recalculated, without regression to the unit product merge. Scope: client-side POS cart merge behavior (`PosCartState`); the shared model fields. Server-side weight validation is owned by `server-cart-unit-type-095`; client-side mutation serialization by `cart-mutation-serialization-020`.

## Synopsis

When a weighable product is added and a line with the same product id and `UnitType == "Weight"` already exists, the cart consolidates both into one line: weights are summed, the `LineTotal` is recalculated from the total weight and unit price, and `Quantity` stays at 1. The combined weight is clamped to the stock cap `Max(existing line weight, current stock)`, so a stock drop below the weight already in the cart retains that weight instead of shrinking it. Unit products keep their quantity-merge behavior unchanged. Every merge persists through the debounced `LocalStorage` wrapper and notifies `OnChange` subscribers like any other mutation; a persist failure is logged and leaves the in-memory cart usable.

## Acceptance criteria

### Requirement: Merge repeated weighable products
When a weighable product (`UnitType == "Weight"`) is added to the cart and a line with the same `ProductId` and `UnitType == "Weight"` already exists, the cart SHALL consolidate both into a single line, summing the weights and recalculating the `LineTotal` using the total weight and the product's unit price. The `Quantity` of the consolidated line stays at 1. The combined weight SHALL be clamped using the same stock-cap policy applied to quantity mutations: the resulting weight SHALL NOT exceed the stock cap — the greater of the existing line weight and the product's current stock — so that when current stock is below the weight already in the cart, the existing weight is retained.

#### Scenario: Same weighable product added twice
- **WHEN** a weighable product with weight 1.5 kg is added and then the same product with weight 0.5 kg
- **THEN** the cart contains a single line with that product
- **AND** the line weight is 2.0 kg
- **AND** the `LineTotal` is `price × 2.0`

#### Scenario: Different weighable products are not merged
- **WHEN** two weighable products with different `ProductId` are added
- **THEN** the cart contains two independent lines, each with its own weight

#### Scenario: Merge retains existing weight when stock dropped below it
- **WHEN** a cart line holds a weighable product with weight 3.0 kg and the product's current stock is 0
- **AND** another 0.5 kg of the same product is added
- **THEN** the line weight remains 3.0 kg (the stock cap of `Max(3.0, 0)`), matching the clamp policy of quantity updates

### Requirement: Shared model supports weight field
The shared `CartItem` model in `ArggonStores.Shared` SHALL include a nullable `Weight` field so that both POS and Storefront cart implementations can represent weighable products. The `UnitType` field SHALL distinguish between `"Unit"` and `"Weight"` product types.

#### Scenario: Shared model has Weight field
- **WHEN** a `CartItem` is created for a weighable product
- **THEN** the `Weight` field is populated and `UnitType` is `"Weight"`

#### Scenario: Shared model defaults Weight to null for unit products
- **WHEN** a `CartItem` is created for a unit product
- **THEN** the `Weight` field is `null` and `UnitType` is `"Unit"`

### Requirement: No regression in unit products
The quantity merge of unit products (`UnitType == "Unit"`) SHALL keep working unchanged: adding the same unit product twice sums the `Quantity` into a single line.

#### Scenario: Repeated unit product still sums quantity
- **WHEN** a unit product is added and then the same product again
- **THEN** the cart contains a single line with `Quantity = 2`

### Requirement: Persistence and notification after the merge
When a weighable product merge occurs, the cart state SHALL be persisted to localStorage via the `LocalStorage` ES module wrapper and notify `OnChange` subscribers, like any other mutation. This applies to both POS and Storefront cart implementations that support weight merge.

#### Scenario: Merge triggers persistence and notification
- **WHEN** a weighable product that already exists in the cart is added
- **THEN** the cart persists the consolidated state via `LocalStorage.SetItemAsync`
- **AND** the `OnChange` event is fired

#### Scenario: Weight merge works in POS cart via PosCartState
- **WHEN** a weighable product is added to the POS cart and a line with the same `ProductId` and `UnitType == "Weight"` already exists
- **THEN** the weights are summed into a single line
- **AND** the cart persists via `LocalStorage.SetItemAsync` under key `pos_cart`
- **AND** the `OnChange` event fires

#### Scenario: Persist failure during a merge keeps the cart usable
- **WHEN** the debounced persist of a merged cart fails (for example, storage quota exceeded)
- **THEN** the failure is logged as a warning and the merged in-memory cart remains usable for the session
- **AND** no error is thrown at the mutation site on the internal (timer/dispose) flush path

### Verification checklist

- [ ] Merge repeated weighable products — scenarios below stay green
- [ ] Shared model supports weight field — scenarios below stay green
- [ ] No regression in unit products — scenarios below stay green
- [ ] Persistence and notification after the merge — scenarios below stay green

