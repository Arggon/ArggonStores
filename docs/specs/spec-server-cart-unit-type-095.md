---
spec_id: server-cart-unit-type-095
title: Server Cart Unit Type
status: implemented
created: 2026-09-16
---

# Spec: Server Cart Unit Type (server-cart-unit-type-095)

## Purpose

# Server Cart Unit Type Specification

Make the server cart response self-contained: each cart line carries its product's unit type so clients render restored lines with the correct unit or weight quantity without extra lookups, and weight quantities are validated against a single shared step constant.

## Design

Migrated verbatim from `openspec/specs/server-cart-unit-type/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`server-cart-unit-type` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Requirement: Shared weight step validation
Weight quantities submitted to the cart SHALL be validated as multiples of a weight step constant defined once in the shared cart model, and both client entry validation and server validation SHALL use that same constant.

#### Scenario: Invalid weight quantity rejected
- **WHEN** a client submits a cart line with a weighable product and weight 0.3
- **THEN** the server rejects the request with a validation error indicating the weight must be a multiple of the weight step

#### Scenario: Valid weight quantity accepted
- **WHEN** a client submits a cart line with a weighable product and weight 1.5
- **THEN** the server accepts the line

#### Scenario: Exact decimal comparison
- **WHEN** any weight quantity is validated against the weight step
- **THEN** the validation uses exact decimal arithmetic and accepts exactly the decimal multiples of the step, with no floating-point tolerance margin

### Verification checklist

- [ ] Cart response exposes line unit type — scenarios below stay green
- [ ] Restored lines render correct quantity format — scenarios below stay green
- [ ] Shared weight step validation — scenarios below stay green

