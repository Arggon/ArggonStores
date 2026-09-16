---
spec_id: cart-upsert-optimistic-concurrency-024
title: Cart Upsert Optimistic Concurrency
status: implemented
created: 2026-09-16
---

# Spec: Cart Upsert Optimistic Concurrency (cart-upsert-optimistic-concurrency-024)

## Purpose

# cart-upsert-optimistic-concurrency Specification

Optimistic concurrency on e-commerce cart upserts using RowVersion, preventing lost updates and phantom items between concurrent requests on the same cart.

## Design

Migrated verbatim from `openspec/specs/cart-upsert-optimistic-concurrency/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`cart-upsert-optimistic-concurrency` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Concurrent upserts on the same cart SHALL be serialized via optimistic concurrency
When two concurrent upsert requests target the same cart, the system SHALL detect the conflict at save time and reject the second write. The second `SaveChanges` SHALL fail with a concurrency error that the service layer surfaces as an explicit Conflict result which maps to HTTP 409 Conflict. The conflict SHALL originate from the cart row's concurrency token, not only from the item delete/re-insert race.

#### Scenario: Second concurrent upsert fails
- **WHEN** two requests concurrently upsert the same cart with different items
- **THEN** exactly one request succeeds and returns the updated cart
- **AND** the other request fails with a concurrency error (HTTP 409)
- **AND** the cart retains the items from the successful request only

#### Scenario: Conflict originates from cart row token
- **WHEN** two requests concurrently upsert the same cart
- **THEN** the losing request fails because the cart row's concurrency token changed since it was read
- **AND** the conflict is detected even if both requests would otherwise produce identical item sets

#### Scenario: No phantom items after concurrent upsert
- **WHEN** two requests concurrently upsert the same cart
- **THEN** the final cart contains only items from exactly one of the two requests
- **AND** the cart does not contain a mix of items from both requests

### Requirement: Successful upsert SHALL update the concurrency token
The concurrency token of the cart row SHALL be maintained by the database and SHALL change automatically on every cart row update, so subsequent concurrent requests detect the change. The token SHALL NOT be regenerated or managed by application code.

#### Scenario: RowVersion changes after upsert
- **WHEN** a cart is successfully upserted
- **THEN** the concurrency token of the cart row is different from before the upsert
- **AND** a direct database read confirms the token changed after the update

### Requirement: Atomicity of item replacement is preserved
The existing atomicity guarantee from #157 SHALL remain: the delete and re-add of items happens in a single `SaveChangesAsync`. The concurrency check happens as part of that same save, not as a separate operation.

#### Scenario: Atomic replacement with concurrency check
- **WHEN** an upsert replaces all items in a cart
- **THEN** the delete of old items and insert of new items commit together or not at all
- **AND** if the concurrency token conflicts, the entire operation rolls back and the cart retains its previous items

### Requirement: Error message SHALL be descriptive
When a concurrency conflict is detected, the conflict result returned to the client SHALL carry a message indicating that the cart was modified by another operation and suggesting a retry. The mapping from conflict to HTTP 409 SHALL NOT depend on this message's wording.

#### Scenario: Concurrency error message
- **WHEN** a concurrent upsert is rejected due to a concurrency token conflict
- **THEN** the response includes a message indicating the cart was modified by another operation

### Verification checklist

- [ ] Concurrent upserts on the same cart SHALL be serialized via optimistic concurrency — scenarios below stay green
- [ ] Successful upsert SHALL update the concurrency token — scenarios below stay green
- [ ] Atomicity of item replacement is preserved — scenarios below stay green
- [ ] Error message SHALL be descriptive — scenarios below stay green

