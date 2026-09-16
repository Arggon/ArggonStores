---
spec_id: pos-add-item-modal-072
title: POS Add Item Modal
status: implemented
created: 2026-09-16
---

# Spec: POS Add Item Modal (pos-add-item-modal-072)

## Purpose

# pos-add-item-modal Specification

Mobile-optimized POS add-to-cart modal that fits within viewport, provides compact header card, and consistent structure across product unit types.

## Design

Migrated verbatim from `openspec/specs/pos-add-item-modal/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`pos-add-item-modal` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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
- **THEN** the modal content is contained within the visible screen area, with internal scrolling as the only overflow mechanism

### Requirement: Compact header card on mobile
On viewports below the md breakpoint, the add-to-cart modals SHALL present the product identity in a compact horizontal header — small product thumbnail beside category, name, SKU, and unit price — instead of a full-width square image block.

#### Scenario: Product header layout on mobile
- **WHEN** either add-to-cart modal opens on a mobile viewport
- **THEN** the product image renders as a small thumbnail (not exceeding roughly one quarter of the viewport width) arranged horizontally with the product name, category, SKU, and price

#### Scenario: Desktop layout unchanged
- **WHEN** either add-to-cart modal opens on a viewport at or above the md breakpoint
- **THEN** the existing two-column layout (large image beside details) is preserved

### Requirement: Cancel is a first-class action beside Add to Cart
Both add-to-cart modals SHALL render an outlined "Cancelar" button in the same action row as the primary "Agregar al Carrito" button, positioned so it remains visible without scrolling on mobile viewports.

#### Scenario: Tapping Cancel closes the modal without adding to cart
- **GIVEN** the cashier has entered a valid weight or quantity
- **WHEN** the cashier taps "Cancelar"
- **THEN** the modal closes and no item is added to the cart

#### Scenario: Action row visibility on mobile
- **WHEN** either add-to-cart modal opens on a mobile viewport
- **THEN** "Cancelar" and "Agregar al Carrito" appear side by side in one row, both fully visible

### Requirement: Consistent structure across product unit types
The weight and unit add-to-cart modals SHALL share a single structural template so that layout, spacing, typography scale, stepper presentation, error-badge styling, and action-row behavior are identical between them; only the quantity input semantics differ (decimal kilograms vs integer units).

#### Scenario: Visual consistency check
- **WHEN** the weight modal and the unit modal are compared on the same mobile viewport
- **THEN** header arrangement, paddings, type scale, stepper dimensions, subtotal placement, and action-row layout are identical

#### Scenario: Variant-specific input preserved
- **WHEN** the weight modal is used for a weighable product
- **THEN** the stepper accepts decimal kilograms in 0.1 steps as defined by the weight-entry-input capability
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

### Verification checklist

- [ ] Mobile add-to-cart modal fits within the viewport — scenarios below stay green
- [ ] Compact header card on mobile — scenarios below stay green
- [ ] Cancel is a first-class action beside Add to Cart — scenarios below stay green
- [ ] Consistent structure across product unit types — scenarios below stay green
- [ ] In-cart stock gating counts only matching unit-type lines — scenarios below stay green

