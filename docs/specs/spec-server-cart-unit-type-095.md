---
spec_id: server-cart-unit-type-095
title: Server Cart Unit Type
status: implemented
created: 2026-09-16
---

# Spec: Server Cart Unit Type (server-cart-unit-type-095)

## Purpose

Make the server cart response self-contained: each cart line carries its product's unit type so clients render restored lines with the correct unit or weight quantity without extra lookups, and weight quantities are validated against shared quantity rules. Scope: the server cart read/upsert response mapping and server-side quantity validation; client-side rendering of restored lines.

## Synopsis

The server cart response includes each line's unit type (`"Unit"` or `"Weight"`), populated from the product record when the response is built, so clients render restored lines without catalog lookups. Weight quantities submitted to the cart are validated server-side by an exact decimal rule: at most 2 decimal places (compared with `MidpointRounding.ToEven`, no floating-point tolerance), and unit-product quantities must be positive whole units. The shared cart model defines the client-side entry step per unit type (`CartItem.QuantityStepFor`: 0.1 for weight, 1 for unit), which clients use to step quantity entry.

## Acceptance criteria

### Requirement: Cart response exposes line unit type
The server cart response SHALL include, for each cart line, the unit type of the product in that line (`"Unit"` or `"Weight"`), populated from the product record when the response is built.

#### Scenario: Weight line in cart response
- **WHEN** the cart contains a line for a weighable product with weight 1.5
- **THEN** the cart response line reports unit type `"Weight"` and the exact weight 1.5

#### Scenario: Unit line in cart response
- **WHEN** the cart contains a line for a unit-sold product with quantity 3
- **THEN** the cart response line reports unit type `"Unit"` and quantity 3

### Requirement: Restored lines render correct quantity format
When a client restores cart lines from the server, each line SHALL be displayed using the unit type provided by the server response, without requiring additional catalog lookups.

#### Scenario: Fractional weight line restored from server
- **WHEN** a cart is restored from the server with a line whose product unit type is `"Weight"` and weight is 1.5
- **THEN** the line is displayed as "1.5 kg", not as a rounded unit quantity

#### Scenario: Product absent from client catalog
- **WHEN** a restored cart line's product is not present in the client's product cache
- **THEN** the line still renders with the unit type provided by the server response

### Requirement: Shared quantity rules for cart lines
The shared cart model SHALL define the client-side quantity entry step per unit type in one place (`CartItem.QuantityStepFor`: 0.1 for `"Weight"`, 1 for `"Unit"`), and client weight entry SHALL step in multiples of that constant. Server-side cart validation SHALL enforce, per line: a positive quantity; whole-unit quantities for unit products; and weight quantities with at most 2 decimal places, using exact decimal arithmetic (`MidpointRounding.ToEven` comparison, no floating-point tolerance margin).

> Note: this diverges from the original "weight step multiple" formulation — the server accepts any weight with at most 2 decimal places (for example 0.05 or 1.75), not only multiples of the 0.1 client entry step. The spec records the behavior as implemented; aligning the server rule with the shared step constant is a tracked follow-up.

#### Scenario: Weight quantity with too many decimal places rejected
- **WHEN** a client submits a cart line with a weighable product and weight 0.333
- **THEN** the server rejects the request with a validation error indicating at most 2 decimal places are allowed for weight products

#### Scenario: Two-decimal weight quantity accepted
- **WHEN** a client submits a cart line with a weighable product and weight 1.75
- **THEN** the server accepts the line

#### Scenario: Exact decimal comparison
- **WHEN** any weight quantity is validated against the 2-decimal-place rule
- **THEN** the validation uses exact decimal arithmetic and accepts exactly the quantities representable within 2 decimal places, with no floating-point tolerance margin

#### Scenario: Unit product with fractional quantity rejected
- **WHEN** a client submits a cart line with a unit-sold product and quantity 2.5
- **THEN** the server rejects the request with a validation error indicating whole units only

### Verification checklist

- [ ] Cart response exposes line unit type — scenarios below stay green
- [ ] Restored lines render correct quantity format — scenarios below stay green
- [ ] Shared quantity rules for cart lines — scenarios below stay green

