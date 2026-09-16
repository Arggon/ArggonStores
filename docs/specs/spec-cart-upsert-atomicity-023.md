---
spec_id: cart-upsert-atomicity-023
title: Cart Upsert Atomicity
status: implemented
created: 2026-09-16
---

# Spec: Cart Upsert Atomicity (cart-upsert-atomicity-023)

## Purpose

# cart-upsert-atomicity Specification

Ensure the storefront cart upsert update path is transactional: when a cart's items are replaced, the delete and re-add commit atomically or not at all, so a failed update never leaves the cart empty.

## Design

Migrated verbatim from `openspec/specs/cart-upsert-atomicity/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`cart-upsert-atomicity` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Cart upsert update is atomic
When a storefront cart is updated (the `CartId` is present in the request), the replacement of the cart's items SHALL be transactional: the existing items are removed and the new items are inserted in a single atomic operation. If any part of the update fails, the cart SHALL retain its previous items.

#### Scenario: Successful update replaces items
- **WHEN** an existing cart is updated with a valid set of items
- **THEN** the cart contains exactly the new items
- **AND** the cart totals reflect the new items

#### Scenario: Failed update keeps previous items
- **WHEN** an existing cart update fails for any reason after the delete point (for example insufficient stock, a non-positive quantity, or a product without a configured price)
- **THEN** the cart keeps its previous items in the database
- **AND** no partial state (zero or partially replaced items) is persisted

### Requirement: Cart create path is unchanged
When a cart is created (no `CartId` in the request), the behavior SHALL remain as before: a new cart with the requested items is created.

#### Scenario: Create new cart
- **WHEN** a new cart is created with valid items
- **THEN** a new cart is persisted with those items
- **AND** the operation reports the cart as created

### Requirement: Failed update does not corrupt item count
A failed update SHALL never leave the cart with zero items in the database as a side effect of the failed operation.

#### Scenario: Validation failure leaves item count intact
- **WHEN** an update to a cart that currently holds one or more items fails validation
- **THEN** the cart continues to hold its previous items
- **AND** the item count after the failed update equals the item count before the update

### Verification checklist

- [ ] Cart upsert update is atomic — scenarios below stay green
- [ ] Cart create path is unchanged — scenarios below stay green
- [ ] Failed update does not corrupt item count — scenarios below stay green

