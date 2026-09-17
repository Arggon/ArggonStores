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
The shared cart model SHALL define the quantity step per unit type in one place (`CartItem.QuantityStepFor`: `WeightQuantityStep` = 0.1 for `"Weight"`, `UnitQuantityStep` = 1 for `"Unit"`). Client quantity entry SHALL step in, and snap typed values to, multiples of that constant. Server-side cart validation (CartService and SaleService) SHALL enforce, per line: a positive quantity; whole-unit quantities for unit products; and weight quantities that are exact multiples of the shared 0.1 kg step, using exact decimal arithmetic (no floating-point tolerance margin).

> Unified per task-unify-weight-quantity-step-client-vs-server: the earlier rule (server accepted any weight with at most 2 decimal places, e.g. 0.05 or 1.75) is replaced by the shared step multiple — client and server now share `CartItem.WeightQuantityStep` so neither can produce a quantity the other rejects.

#### Scenario: Weight quantity off the shared step rejected
- **WHEN** a client submits a cart line with a weighable product and weight 1.75 (or 0.05, 0.333)
- **THEN** the server rejects the request with a validation error indicating weight quantities must be multiples of 0.1 kg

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

