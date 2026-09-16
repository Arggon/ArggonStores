---
spec_id: customer-checkout-042
title: Customer Checkout
status: implemented
created: 2026-09-16
---

# Spec: Customer Checkout (customer-checkout-042)

## Purpose

# Customer Checkout Specification

Pre-filled checkout and saved-address selection for authenticated shoppers across all vendor storefronts, with guest checkout preserved unchanged and the guest cart carried into the authenticated session.

## Design

Migrated verbatim from `openspec/specs/customer-checkout/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`customer-checkout` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Pre-filled checkout for authenticated shoppers
The system SHALL pre-fill the storefront checkout form with the authenticated customer's name, email, and phone number. The shopper SHALL be able to edit the pre-filled values for the current order without altering their saved profile.

#### Scenario: Authenticated shopper opens checkout
- **WHEN** a customer with a saved profile opens the checkout on any vendor storefront
- **THEN** name, email, and phone are already filled with their profile values

#### Scenario: Order-only edit
- **WHEN** the shopper modifies the pre-filled values before placing the order
- **THEN** the order uses the edited values and the saved profile is unchanged
### Requirement: Saved-address selection at checkout
The system SHALL let authenticated shoppers choose a saved shipping address, edit it for the order, or save a new address at checkout, designating one address as default.

#### Scenario: Selecting a saved address
- **WHEN** the shopper selects a saved address at checkout
- **THEN** the shipping fields are filled from the saved address and the order is created with those values

#### Scenario: Saving a new address from checkout
- **WHEN** the shopper completes checkout choosing to save the entered address
- **THEN** the address is stored on their profile and offered on subsequent checkouts on any vendor storefront
### Requirement: Guest cart binds on login
The system SHALL associate the shopper's in-progress cart with their customer identity upon login, preserving its items into the authenticated session.

#### Scenario: Cart survives login
- **WHEN** a guest adds items to the cart and then logs in on the same storefront
- **THEN** the cart items remain available in the authenticated session
### Requirement: Guest checkout unchanged
The system SHALL keep the guest checkout experience identical to its current behavior for unauthenticated shoppers.

#### Scenario: Guest shopper checkout
- **WHEN** an unauthenticated shopper completes checkout
- **THEN** no saved data is offered, nothing is stored to any profile, and the order has no customer association
### Requirement: Checkout form reveal scrolls into view and moves focus
When the shopper taps "Finalizar Compra" and the checkout form is revealed inside the cart aside, the system SHALL scroll the form into view and move keyboard focus to the first form field (customer name). The scroll behavior SHALL be smooth by default and SHALL fall back to instant scrolling when the user prefers reduced motion. The focused field MUST NOT be completely obscured by sticky headers or footers.

#### Scenario: Form revealed on mobile viewport
- **WHEN** a shopper on a mobile viewport is positioned away from the cart aside and taps "Finalizar Compra"
- **THEN** the page scrolls so the customer name field is within the viewport, the field is not obscured, and the field receives focus

#### Scenario: Form revealed on desktop viewport
- **WHEN** a shopper on a desktop viewport taps "Finalizar Compra"
- **THEN** the customer name field receives focus and is fully visible within the cart aside

#### Scenario: Reduced motion preference
- **WHEN** the shopper's system has `prefers-reduced-motion: reduce` enabled and the checkout form is revealed
- **THEN** the scroll to the form occurs without smooth-scroll animation and the field still receives focus
### Requirement: Checkout confirmation reflects payment preference outcome truthfully
When an order is created and the payment preference request succeeds, the order confirmation SHALL NOT display a payment-generation error. A payment-generation error SHALL be shown only when the payment preference request actually failed or returned no usable checkout link.

#### Scenario: Successful preference shows no payment error
- **WHEN** the shopper completes checkout and the payment preference call succeeds with a checkout link
- **THEN** the order confirmation shows the order details without a payment-link error message

#### Scenario: Checkout focus behavior is preserved
- **WHEN** the shopper opens the checkout form
- **THEN** the customer name input receives keyboard focus

### Verification checklist

- [ ] Pre-filled checkout for authenticated shoppers — scenarios below stay green
- [ ] Saved-address selection at checkout — scenarios below stay green
- [ ] Guest cart binds on login — scenarios below stay green
- [ ] Guest checkout unchanged — scenarios below stay green
- [ ] Checkout form reveal scrolls into view and moves focus — scenarios below stay green
- [ ] Checkout confirmation reflects payment preference outcome truthfully — scenarios below stay green

