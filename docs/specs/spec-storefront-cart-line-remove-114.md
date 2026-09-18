---
spec_id: storefront-cart-line-remove-114
title: Storefront Cart Line Remove
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Line Remove (storefront-cart-line-remove-114)

## Purpose

Shoppers need a direct way to drop a product from the cart without nudging a quantity stepper to zero, especially for weight lines where "zero" is multiple stepper taps away. This capability scopes the explicit per-line removal in the storefront cart: a dedicated remove control on each cart line, the quantity-to-zero path that must keep working beside it, optimistic UI updates that never wait on the server, and removal feedback announced to assistive technology. Invariants: removal is a single gated cart mutation that persists locally and synchronizes with the server cart; server-side disagreement (409 conflict, insufficient stock) is reconciled through `storefront-cart-sync-feedback-117`, and restoring a removed line is owned by `storefront-cart-remove-undo-116`.

## Synopsis

Every storefront cart line carries a delete control that removes the line in one activation; setting a line's quantity to zero remains an equivalent removal path. Removal is optimistic: the line, the remaining totals, and the subtotal update immediately, before any server round-trip completes. Each removal persists the change to local storage and enqueues exactly one server-cart synchronization. The cart live region announces the removal politely through a region that exists in the document before the change occurs. When the server later disagrees with the removal, the disagreement surfaces through `storefront-cart-sync-feedback-117`, never as a silent revert.

## Acceptance criteria

### Requirement: Explicit per-line remove control
The storefront cart SHALL provide an explicit remove control on each cart line. Activating it SHALL remove the line from the cart, update line totals and the cart subtotal, persist the change locally, and synchronize the removal with the server cart. The UI SHALL reflect the removal immediately, without waiting for the server synchronization to complete.

#### Scenario: Remove a line with the remove control
- **WHEN** the customer activates the remove control on a cart line in the storefront cart aside
- **THEN** the line disappears from the cart, the remaining lines and the subtotal are recalculated, and the change is persisted and synchronized

#### Scenario: Remove the last line
- **WHEN** the customer removes the only line in the cart
- **THEN** the cart renders its empty state without errors

#### Scenario: UI reflects the removal before the server responds
- **GIVEN** the server cart synchronization is slow or still in flight (including another queued mutation holding the mutation gate)
- **WHEN** the customer activates the remove control
- **THEN** the line disappears from the cart immediately, before the synchronization completes, and any server-side disagreement is reconciled afterwards through the existing sync feedback

#### Scenario: Removal synchronization fails without a line to blame
- **GIVEN** the server cart synchronization fails after the removal (network or unexpected server error)
- **WHEN** no pending Add/Update mutation attributes the failure to another line
- **THEN** the line stays removed locally and the failure surfaces as the cart-level sync-error banner with its retry action (see `storefront-cart-sync-feedback-117`), not as a silent swallow

### Requirement: Quantity-to-zero remains a removal path
Setting a line's quantity to zero (via the stepper decrement or direct input) SHALL continue to remove the line, in addition to the explicit remove control.

#### Scenario: Decrement to zero removes the line
- **WHEN** the customer decrements a line with quantity 0.5 (weight) or 1 (unit) to zero
- **THEN** the line is removed and the totals are updated

### Requirement: Remove feedback is announced to assistive technology
The storefront cart SHALL announce line removals and quantity changes to assistive technology through a live region that exists in the document before the change occurs.

#### Scenario: Removal announcement
- **WHEN** the customer removes a cart line
- **THEN** the live region announces the removal (e.g. product removed, updated item count or subtotal)

### Verification checklist

- [ ] Explicit per-line remove control — scenarios below stay green
- [ ] Quantity-to-zero remains a removal path — scenarios below stay green
- [ ] Remove feedback is announced to assistive technology — scenarios below stay green

