---
spec_id: storefront-cart-remove-undo-116
title: Storefront Cart Remove Undo
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Remove Undo (storefront-cart-remove-undo-116)

## Purpose

# storefront-cart-remove-undo Specification

Governs the undo affordance offered after a storefront cart line is removed (delete control or quantity reduced to zero): offering the undo, restoring the removed line, dismissal rules, and assistive-technology announcement.

## Design

Migrated verbatim from `openspec/specs/storefront-cart-remove-undo/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-cart-remove-undo` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Undo offer after cart line removal
The storefront cart SHALL offer an undo action immediately after a cart line is removed by any removal path (delete control or quantity reduced to zero). The undo offer SHALL name the removed product and SHALL NOT block interaction with the rest of the cart.

#### Scenario: Undo offered after delete-button removal
- **GIVEN** a cart with at least one line
- **WHEN** the customer removes a line using the line's delete control
- **THEN** the line is removed from the cart and a non-blocking undo offer naming the removed product is displayed in the cart panel

#### Scenario: Undo offered after quantity-to-zero removal
- **GIVEN** a cart line with an editable quantity
- **WHEN** the customer reduces the line's quantity to zero
- **THEN** the line is removed from the cart and the same undo offer is displayed

#### Scenario: Undo is non-blocking
- **WHEN** the undo offer is displayed
- **THEN** the customer can still browse the remaining cart lines, adjust quantities, and continue to checkout without dismissing the offer

### Requirement: Undo restores the removed line
The system SHALL restore the removed line with its previous product, quantity, and unit when the customer activates the undo action. Restoring SHALL update totals, the cart badge, and any persisted cart state the same way as adding the line.

#### Scenario: Successful restore
- **GIVEN** a line was removed and the undo offer is active
- **WHEN** the customer activates the undo action
- **THEN** the line reappears in the cart with its previous quantity and unit, totals and cart badge reflect the restored line, and the undo offer is dismissed

#### Scenario: Restore rejected when stock is insufficient
- **GIVEN** a line was removed and its available stock has since dropped below the removed quantity
- **WHEN** the customer activates the undo action
- **THEN** the line is restored at its previous quantity, the server rejects the over-stock quantity, and the existing per-line insufficient-stock feedback (with the server's available quantity) is shown so the customer can adjust

#### Scenario: Restore conflicts with server cart state
- **GIVEN** a line was removed and the undo action is activated
- **WHEN** the server rejects the restore because of out-of-date cart state
- **THEN** the existing cart sync feedback and recovery actions are used, without losing the customer's intent to re-add the item

### Requirement: Undo offer dismissal
The undo offer SHALL remain visible long enough for the customer to act on it — at least 8 seconds — and SHALL provide an explicit dismiss control. The system SHALL dismiss the undo offer when a new cart mutation occurs, and SHALL replace it when another line is removed.

#### Scenario: Explicit dismissal
- **WHEN** the customer activates the dismiss control on the undo offer
- **THEN** the offer disappears and the removed line stays removed

#### Scenario: Timed expiry
- **GIVEN** the undo offer is displayed and the customer does not interact with it
- **WHEN** the offer's display time has elapsed
- **THEN** the offer disappears automatically and the removed line stays removed

#### Scenario: Superseded by a new removal
- **WHEN** the customer removes another line while an undo offer is active
- **THEN** the offer is replaced with an undo offer for the most recently removed line

#### Scenario: Dismissed by a new cart mutation
- **WHEN** the customer performs another cart action (adding a product or changing a quantity) while an undo offer is active
- **THEN** the offer is dismissed and the most recent action takes effect normally

### Requirement: Undo offer accessibility
The undo offer SHALL be announced politely to assistive technology through the cart's existing live region, SHALL be operable by keyboard, and its interactive controls SHALL meet the 48x48px touch target rule from DESIGN.md.

#### Scenario: Announcement to assistive technology
- **WHEN** the undo offer is displayed
- **THEN** a polite message naming the removed product and the undo action is announced via the cart's live region without moving keyboard focus

#### Scenario: Keyboard operation
- **WHEN** the customer reaches the undo offer using keyboard navigation
- **THEN** both the undo and dismiss controls can be activated with the keyboard and have a touch target of at least 48x48 pixels

### Requirement: Immediate undo restore feedback
The undo restore SHALL re-render the restored line immediately from the removal snapshot — product, quantity, and unit — without waiting for server round-trips. Server-side reconciliation (re-pricing, cart synchronization) SHALL run afterwards and SHALL NOT produce a visible cart update unless cart data actually changed.

#### Scenario: Line reappears before the server responds
- **GIVEN** a line was removed and the undo offer is active
- **WHEN** the customer activates the undo action while the product lookup and cart synchronization are still pending
- **THEN** the line reappears immediately with the snapshot's quantity and unit, and the undo offer is consumed

#### Scenario: Reconciliation without a spurious refresh
- **GIVEN** the line was restored and the server re-price lookup returns data identical to what the UI already renders
- **WHEN** the reconciliation runs
- **THEN** no visible cart update occurs (totals, badge, and lines remain unchanged), and the subsequent synchronization proceeds normally

#### Scenario: Reconciliation applies real changes
- **GIVEN** the line was restored and the product has since repriced or its stock changed
- **WHEN** the reconciliation runs
- **THEN** the restored line's price, tax rate, and stock are updated in place to the server values

### Verification checklist

- [ ] Undo offer after cart line removal — scenarios below stay green
- [ ] Undo restores the removed line — scenarios below stay green
- [ ] Undo offer dismissal — scenarios below stay green
- [ ] Undo offer accessibility — scenarios below stay green
- [ ] Immediate undo restore feedback — scenarios below stay green

