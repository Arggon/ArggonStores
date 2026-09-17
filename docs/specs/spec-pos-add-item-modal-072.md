---
spec_id: pos-add-item-modal-072
title: POS Add Item Modal
status: implemented
created: 2026-09-16
---

# Spec: POS Add Item Modal (pos-add-item-modal-072)

## Purpose

Mobile-optimized POS add-to-cart modal that fits within the viewport, provides a
compact header card, and consistent structure across product unit types. The modal is
the single gate between a product selection (click or barcode scan per
`barcode-scanning-010`) and a cart line: it owns quantity semantics per unit type
(decimal kilograms vs integer units) and the in-cart stock gating shown to the
cashier. Server-side stock deduction at sale time is owned by `pos-stock-atomic-deduction-080`.

*Migrated verbatim from `openspec/specs/pos-add-item-modal/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); synopsis, error paths, and mobile-header
wording rewritten per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

Both add-to-cart modals (weight and unit) share one structural template
(`PosAddItemModalLayout`) so layout, typography, stepper, stock badge, and action row
are identical; only the quantity input semantics differ. On viewports below the md
breakpoint (768px) the modal renders a compact header with a fixed 256×128 px image
block and the product identity, and the whole modal is scrollable internally
(`max-h-[90dvh]`, `overflow-y-auto`) so no content is clipped by the viewport. The
action row always exposes an outlined "Cancelar" control beside the primary
"Agregar al Carrito" button; cancelling closes the modal without mutating the cart.
The unit modal computes in-cart quantity from cart lines whose unit type matches the
product's unit type only, disabling Add to Cart when the matching lines already
exhaust available stock. A confirmed add is capped by the product's stock: a weight
entry above stock is clamped down to stock, and a unit quantity merges into an
existing matching line up to the stock cap.

## Acceptance criteria

### Requirement: Mobile add-to-cart modal fits within the viewport
When a cashier opens the POS add-to-cart modal (weight or unit product) on a mobile-sized viewport (below the md breakpoint), the complete modal — product header, quantity/weight stepper, estimated subtotal, and both action buttons — SHALL be visible and reachable without page-level scrolling or clipped content.

#### Scenario: Opening the weight modal on a phone
- **GIVEN** a weighable product is selected at POS checkout on a viewport narrower than the md breakpoint
- **WHEN** the weight-entry modal opens
- **THEN** the "Agregar al Carrito" button and the Cancel control are fully visible above the bottom of the viewport

#### Scenario: Opening the unit modal on a phone
- **GIVEN** a unit product is selected at POS checkout on a viewport narrower than the md breakpoint
- **WHEN** the unit-product modal opens
- **THEN** the "Agregar al Carrito" button and the Cancel control are fully visible above the bottom of the viewport

#### Scenario: Modal content never exceeds the screen height
- **WHEN** either add-to-cart modal is open on any viewport size
- **THEN** the modal is capped at 90% of the dynamic viewport height (`max-h-[90dvh]`) and the only overflow mechanism is scrolling inside the modal

### Requirement: Compact header card on mobile
On viewports below the md breakpoint, the add-to-cart modals SHALL present the product identity in a compact header — a fixed 256×128 px image block above the category, name, SKU, and unit price — instead of a full-width square image block. On viewports at or above the md breakpoint the two-column layout (large square image beside details) SHALL be preserved.

#### Scenario: Product header layout on mobile
- **WHEN** either add-to-cart modal opens on a mobile viewport
- **THEN** the product image renders as a fixed 256×128 px (Tailwind `w-64 h-32`) rounded block, centered above the product name, category, SKU, and price, and the large square image column is not rendered

#### Scenario: Desktop layout unchanged
- **WHEN** either add-to-cart modal opens on a viewport at or above the md breakpoint
- **THEN** the existing two-column layout (large image beside details) is preserved

### Requirement: Cancel is a first-class action beside Add to Cart
Both add-to-cart modals SHALL render an outlined "Cancelar" button in the same action area as the primary "Agregar al Carrito" button, positioned so it remains visible without scrolling on mobile viewports.

#### Scenario: Tapping Cancel closes the modal without adding to cart
- **GIVEN** the cashier has entered a valid weight or quantity
- **WHEN** the cashier taps "Cancelar"
- **THEN** the modal closes and no item is added to the cart

#### Scenario: Action row visibility on mobile
- **WHEN** either add-to-cart modal opens on a mobile viewport
- **THEN** "Cancelar" and "Agregar al Carrito" are both fully visible without scrolling the page

### Requirement: Consistent structure across product unit types
The weight and unit add-to-cart modals SHALL share a single structural template so that layout, spacing, typography scale, stepper presentation, error-badge styling, and action-row behavior are identical between them; only the quantity input semantics differ (decimal kilograms vs integer units).

#### Scenario: Visual consistency check
- **WHEN** the weight modal and the unit modal are compared on the same mobile viewport
- **THEN** header arrangement, paddings, type scale, stepper dimensions, subtotal placement, and action-row layout are identical

#### Scenario: Variant-specific input preserved
- **WHEN** the weight modal is used for a weighable product
- **THEN** the stepper accepts decimal kilograms with up to 2 decimal places (0.01 grid)
- **AND** when the unit modal is used for a unit product, the stepper accepts whole units only

#### Scenario: Stock badge styling consistent
- **WHEN** either modal displays an out-of-stock ("Sin Stock") state
- **THEN** the badge uses the same error color tokens in both modals

### Requirement: In-cart stock gating counts only matching unit-type lines
The POS unit-product modal SHALL compute the in-cart reserved quantity from cart lines whose unit type matches the product's unit type (unit lines), ignoring cart lines of any other unit type for the same product.

#### Scenario: Weight line does not contaminate unit stock gating
- **WHEN** the cart contains a weight line of 1.5 and a unit line of quantity 2 for the same product with 10 units of stock
- **THEN** the modal reports 2 units in cart and 8 units available

#### Scenario: Unit lines are still gated
- **WHEN** the cart contains unit lines for the product totaling the full available stock
- **THEN** the modal disables the Add to Cart action with an out-of-stock indication

### Requirement: Confirmed adds are clamped to stock
When the cashier confirms an add, the cart mutation SHALL cap the line at the product's available stock instead of overshooting it: a weight entry is clamped to the stock cap and a unit quantity merges into any existing matching unit line up to the stock cap. When the requested quantity exceeds the cap, the line is set to the cap and no error is raised to the cashier.

#### Scenario: Weight entry above stock is clamped
- **WHEN** the cashier confirms 5.0 kg for a product with 3.0 kg in stock
- **THEN** the cart line records 3.0 kg

#### Scenario: Unit add merges up to the stock cap
- **WHEN** the cart already holds 8 units of a product with 10 units of stock and the cashier adds 5 more
- **THEN** the existing line is updated to 10 units (the cap), not 13

#### Scenario: Add failure is not swallowed silently
- **WHEN** the `AddItem` cart mutation throws (for example a persistence failure)
- **THEN** the exception is re-dispatched to the page-level error path (`DispatchExceptionAsync`) and the modal is not closed; see `pos-error-boundary-074` for the error surfaces

### Verification checklist

- [ ] Mobile add-to-cart modal fits within the viewport — scenarios below stay green
- [ ] Compact header card on mobile — scenarios below stay green
- [ ] Cancel is a first-class action beside Add to Cart — scenarios below stay green
- [ ] Consistent structure across product unit types — scenarios below stay green
- [ ] In-cart stock gating counts only matching unit-type lines — scenarios below stay green
- [ ] Confirmed adds are clamped to stock — scenarios below stay green
