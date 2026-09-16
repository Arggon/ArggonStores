---
spec_id: storefront-product-card-124
title: Storefront Product Card
status: implemented
created: 2026-09-16
---

# Spec: Storefront Product Card (storefront-product-card-124)

## Purpose

The product card is the storefront's atomic commerce unit: every product a shopper sees is presented through it, on viewports from 320 px phones to wide desktops. Because it is the element the shopper taps to buy, its layout must never let the add-to-cart action collide with the price, its action must always meet the 44 px minimum touch target, and it must never fake interactivity it does not have. This capability covers the card's responsive price/action layout, the touch-target and single-component invariants, and the out-of-stock presentation.

*Card-list stacking and container styling on mobile are the shared pattern owned by `mobile-card-list-pattern-139`; the card's own internal layout is owned here.*

## Synopsis

The storefront renders every product card through a single reusable card component whose add-to-cart action uses the shared design system button primitive (which enforces the 44x44 CSS-pixel minimum touch target). Price and action stack vertically on narrow screens and may share one row from the `sm:` breakpoint upward with at least 12px of separation, never overlapping at any viewport width of 320px or more. Only the add-to-cart action signals clickability; the card body shows no pointer cursor, hover lift, or shadow affordances. An out-of-stock product renders a non-interactive "Agotado" badge instead of the add-to-cart action.

## Acceptance criteria

### Requirement: Price and Add-to-Cart Button Layout

The storefront product card SHALL render the price and the add-to-cart action in a stacked layout (price above, action below) on narrow screens, and MAY share a single row on screens from the small breakpoint (`sm:`) upward. Whenever the price and the action share a row, the system SHALL maintain a minimum visual gap of 12px between them regardless of price length. The layout SHALL NOT allow the add-to-cart action to overlap or touch the price at any viewport width from 320px upward.

#### Scenario: Long price on a mobile viewport
- **WHEN** a product card displays a long formatted price (e.g. `$1.250.000,00/kg`) at a 375px-wide viewport
- **THEN** the add-to-cart action renders below the price (stacked layout), with no overlap and no contact between the two elements

#### Scenario: Wide viewport single row
- **WHEN** the storefront renders at a viewport of 768px or wider
- **THEN** the price and the add-to-cart action may share a row with a gap of at least 12px between them

#### Scenario: Very narrow viewport
- **WHEN** the storefront renders at a viewport of 320px
- **THEN** the card content remains fully visible with no horizontal overflow and no element overlap

### Requirement: Minimum Touch Target for Add-to-Cart

The product card's add-to-cart action SHALL have a touch target of at least 44x44 CSS pixels at every breakpoint.

#### Scenario: Button size verification
- **WHEN** the storefront product card renders at 375px, 768px, or 1280px
- **THEN** the rendered add-to-cart button measures at least 44px in height and 44px in width

### Requirement: Single Reusable Product Card Component

The storefront SHALL render product cards through a single reusable card component, and the add-to-cart action within it SHALL use the shared design system button primitive. The storefront SHALL NOT contain duplicated inline product-card markup in more than one component.

#### Scenario: Card reuse
- **WHEN** the storefront page renders its product grid
- **THEN** every product card is an instance of the shared product card component

#### Scenario: Consistent action styling
- **WHEN** the add-to-cart action renders in a product card
- **THEN** it uses the design system button primitive, which enforces the minimum touch target

### Requirement: No False Clickability Affordances on Product Card

The storefront product card SHALL NOT present interactivity affordances (pointer cursor, hover lift, or hover shadow changes) on elements that are not interactive. Only the add-to-cart action within the card SHALL signal clickability. When the card becomes genuinely navigable in a future capability, this requirement SHALL be revisited.

#### Scenario: Hovering the card body on desktop

- **WHEN** a user hovers the pointer over the product card body (not over the add-to-cart action) on a desktop browser
- **THEN** the cursor remains the default arrow and the card does not lift, shift, or change shadow in a way that implies the whole card is clickable

#### Scenario: Hovering the add-to-cart action

- **WHEN** a user hovers the pointer over the add-to-cart action
- **THEN** the action retains its interactive affordances (interactive cursor and hover state) from the design system button primitive

### Requirement: Zombie Catalog Component Removal

The system SHALL NOT retain the unreferenced `StorefrontCatalog` component or its tests. Any tests covering catalog add-to-cart behavior SHALL be migrated to the reusable product card component.

#### Scenario: No dangling references
- **WHEN** the codebase is searched for `StorefrontCatalog`
- **THEN** no component, page, or route references the deleted component, and the test suite passes

### Requirement: Out-of-stock products render a non-interactive badge
When a product has no stock, the card SHALL render a non-interactive "Agotado" badge (with a block icon) in place of the add-to-cart action; the badge SHALL NOT be a button and SHALL NOT trigger add-to-cart.

#### Scenario: Out-of-stock card shows the badge
- **WHEN** a product card renders for a product without stock
- **THEN** an "Agotado" badge is shown instead of the add-to-cart button, and activating it adds nothing to the cart

### Verification checklist

- [ ] Price and Add-to-Cart Button Layout — scenarios below stay green
- [ ] Minimum Touch Target for Add-to-Cart — scenarios below stay green
- [ ] Single Reusable Product Card Component — scenarios below stay green
- [ ] No False Clickability Affordances on Product Card — scenarios below stay green
- [ ] Zombie Catalog Component Removal — scenarios below stay green
- [ ] Out-of-stock products render a non-interactive badge — scenarios below stay green

