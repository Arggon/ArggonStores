---
spec_id: cart-upsert-optimistic-concurrency-024
title: Cart Upsert Optimistic Concurrency
status: implemented
created: 2026-09-16
---

# Spec: Cart Upsert Optimistic Concurrency (cart-upsert-optimistic-concurrency-024)

## Purpose

# cart-upsert-optimistic-concurrency Specification

Optimistic concurrency on e-commerce cart upserts using the cart row's database-maintained concurrency token (PostgreSQL `xmin`), preventing lost updates and phantom items between concurrent requests on the same cart, together with the transactional atomicity of the item replacement path. Scope: the server-side cart write path (`CartService.UpsertCartAsync` and the cart repository's guarded update). Client-side conflict resolution and localStorage behavior are owned by `cart-state-unification-022`; per-store cart scoping by `store-isolation-109`.

_Absorbs `cart-upsert-atomicity-023` (cart upsert atomicity), consolidated 2026-09-16._

## Synopsis

When two concurrent upserts target the same cart, the cart row's database-maintained concurrency token (`xmin`-based) serializes them: exactly one succeeds, the loser fails with an explicit conflict that maps to HTTP 409 with a retry-suggesting message. When a cart is updated (a `CartId` is present), the item replacement is transactional — old items are deleted and new items inserted in one guarded save, staged only after all validation (positive quantity, whole units for unit products, weight decimal limit, sufficient stock, configured price) has passed, so any failure leaves the previous items persisted. When no `CartId` is present, a new cart is created with the requested items. Reads and upserts are scoped to the requesting store per `store-isolation-109`: an unknown or foreign-store cart id yields a not-found result.

## Acceptance criteria

### Requirement: Concurrent upserts on the same cart SHALL be serialized via optimistic concurrency
When two concurrent upsert requests target the same cart, the system SHALL detect the conflict at save time and reject the second write. The second `SaveChanges` SHALL fail with a concurrency error that the service layer surfaces as an explicit Conflict result which maps to HTTP 409 Conflict. The conflict SHALL originate from the cart row's database-maintained concurrency token (PostgreSQL `xmin`), not only from the item delete/re-insert race.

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

### Requirement: Cart upsert update is atomic
When a storefront cart is updated (the `CartId` is present in the request), the replacement of the cart's items SHALL be transactional: the existing items are removed and the new items are inserted in a single atomic operation (a single `SaveChangesAsync`, inherited from the #157 atomicity guarantee). If any part of the update fails, the cart SHALL retain its previous items. The concurrency check happens as part of that same save, not as a separate operation.

#### Scenario: Atomic replacement with concurrency check
- **WHEN** an upsert replaces all items in a cart
- **THEN** the delete of old items and insert of new items commit together or not at all
- **AND** if the concurrency token conflicts, the entire operation rolls back and the cart retains its previous items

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

### Requirement: Error message SHALL be descriptive
When a concurrency conflict is detected, the conflict result returned to the client SHALL carry a message indicating that the cart was modified by another operation and suggesting a retry. The mapping from conflict to HTTP 409 SHALL NOT depend on this message's wording.

#### Scenario: Concurrency error message
- **WHEN** a concurrent upsert is rejected due to a concurrency token conflict
- **THEN** the response includes a message indicating the cart was modified by another operation

### Verification checklist

- [ ] Concurrent upserts on the same cart SHALL be serialized via optimistic concurrency — scenarios below stay green
- [ ] Successful upsert SHALL update the concurrency token — scenarios below stay green
- [ ] Cart upsert update is atomic — scenarios below stay green
- [ ] Cart create path is unchanged — scenarios below stay green
- [ ] Failed update does not corrupt item count — scenarios below stay green
- [ ] Error message SHALL be descriptive — scenarios below stay green

