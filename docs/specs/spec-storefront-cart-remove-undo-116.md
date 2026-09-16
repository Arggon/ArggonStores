---
spec_id: storefront-cart-remove-undo-116
title: Storefront Cart Remove Undo
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Remove Undo (storefront-cart-remove-undo-116)

## Purpose

One wrong tap deletes minutes of basket building; an undo affordance turns an irreversible mistake into a one-click recovery. This capability scopes the undo offer shown after a storefront cart line is removed by any removal path (delete control or quantity reduced to zero): offering the undo, restoring the removed line from its removal snapshot, dismissal rules, and assistive-technology announcement. Invariants: the removed line is the snapshot (product, quantity, unit, price, tax rate), held in memory only — never persisted; the restore is optimistic and rendered from the snapshot before any server round-trip, with server-side disagreement owned by `storefront-cart-sync-feedback-117`.

## Synopsis

Every cart-line removal — delete control or quantity to zero — produces a non-blocking undo offer naming the removed product. Activating the offer restores the line immediately with the snapshot's quantity, unit, price, and tax rate, updates totals and badge, and consumes the offer. Only one offer exists at a time: a newer removal replaces it, any other cart mutation or explicit dismissal clears it, and it expires automatically after 8 seconds. The offer is announced politely through the cart's live region without moving focus, and both controls are keyboard-operable at the 48×48 px touch-target size. The restore then re-prices from the catalog and synchronizes with the server cart; reconciliation applies only real changes and never a spurious refresh.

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
The undo offer SHALL remain visible for 8 seconds unless dismissed earlier, and SHALL provide an explicit dismiss control. The system SHALL dismiss the undo offer when a new cart mutation occurs, and SHALL replace it when another line is removed.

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
- **THEN** the restored line's price, tax rate, and stock are updated in place to the server values'

#### Scenario: Product lookup fails during restore
- **GIVEN** a line was removed and the undo offer is active
- **WHEN** the catalog lookup for the removed product fails or cannot resolve it (e.g. delisted product, network error)
- **THEN** the line is still restored and displayed using the removal snapshot's product name, quantity, unit, and price, and the server synchronization proceeds with the snapshot values

#### Scenario: Restore merges when the product is back in the cart
- **GIVEN** a line was removed, the undo offer is active, and the same product has meanwhile re-entered the cart (e.g. re-added from the product list)
- **WHEN** the customer activates the undo action
- **THEN** the snapshot's quantity is added on top of the existing line instead of duplicating the product line

#### Scenario: Expired-timer dismissal re-checks the offer
- **GIVEN** the undo offer's 8-second expiry timer elapsed
- **WHEN** the timer callback runs after the offer was already cleared by another mutation or dismissal
- **THEN** the callback dismisses nothing (it re-checks the pending offer before dismissing) and the cart state is unchanged

### Verification checklist

- [ ] Undo offer after cart line removal — scenarios below stay green
- [ ] Undo restores the removed line — scenarios below stay green
- [ ] Undo offer dismissal — scenarios below stay green
- [ ] Undo offer accessibility — scenarios below stay green
- [ ] Immediate undo restore feedback — scenarios below stay green

