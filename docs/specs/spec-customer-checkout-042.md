---
spec_id: customer-checkout-042
title: Customer Checkout
status: implemented
created: 2026-09-16
---

# Spec: Customer Checkout (customer-checkout-042)

## Purpose

Authenticated shoppers should not re-type their identity and address on every purchase, while guests must never be forced through an account wall. This capability scopes the storefront shopper checkout: profile pre-fill and order-local edits for authenticated shoppers, saved-address selection and saving at checkout, binding the guest cart to the customer identity on login, and a guest checkout that stays unchanged. Invariant: checkout form edits are order-local — the only profile write from checkout is the explicit save-address action. Boundaries: the cart synchronization and its error feedback are owned by `storefront-cart-sync-feedback-117` and `cart-upsert-optimistic-concurrency-024`; the order creation contract (including store scoping per `store-isolation-109` and payment preference) belongs to the storefront order family; the POS checkout is `checkout-facade-030`.

## Synopsis

The checkout form pre-fills name, email, and phone from the authenticated customer's profile, never overwriting values the shopper already typed, and edits apply to the order only. Authenticated shoppers pick a saved shipping address, edit it for the order, or save a new address (optionally as default) from checkout. Logging in on a storefront rebinds the in-progress cart to the customer identity so its items survive into the authenticated session. Guest checkout offers nothing saved, stores nothing to any profile, and creates orders with no customer association. On "Finalizar Compra" the revealed form moves keyboard focus to the customer name field. When the order is created but the payment-preference call fails, the confirmation says exactly that — and never shows a payment error when the preference succeeded.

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

> Implementation status (2026-09-19): the reveal choreography is implemented in `StorefrontCheckout` — focus moves to the customer name field, then the form container is scrolled into view via the `window.scrollReveal.intoView` JS helper (`wwwroot/js/scrollReveal.js`), which picks smooth vs instant behavior from `prefers-reduced-motion` (`matchMedia`). Sticky-element clearance has two parts: on narrow viewports the document scrolls and the container's `scroll-mt-24` (96px > the 64px sticky public header) keeps the form clear; on `lg` the cart-aside column itself is sticky and taller than the viewport once the form is revealed — there the document cannot move the form, so the column scrolls internally (`lg:max-h-[calc(100vh-3rem)] lg:overflow-y-auto` on `StorefrontCartAside`), giving `scrollIntoView` a real scrollable ancestor (the form's `scroll-margin-top` applies in that internal scroll port too). Closes the 2026-09-16 gap note (review smoke found the sticky-column case); the SHALL above is fully implemented.
### Requirement: Checkout confirmation reflects payment preference outcome truthfully
When an order is created and the payment preference request succeeds, the order confirmation SHALL NOT display a payment-generation error. A payment-generation error SHALL be shown only when the payment preference request actually failed or returned no usable checkout link.

#### Scenario: Successful preference shows no payment error
- **WHEN** the shopper completes checkout and the payment preference call succeeds with a checkout link
- **THEN** the order confirmation shows the order details without a payment-link error message

#### Scenario: Checkout focus behavior is preserved
- **WHEN** the shopper opens the checkout form
- **THEN** the customer name input receives keyboard focus

#### Scenario: Cart synchronization fails before order creation
- **WHEN** the pre-submit cart synchronization leaves the cart without a server identity
- **THEN** the checkout shows an inline error stating the cart could not be synchronized, keeps the local cart intact, and no order is created

#### Scenario: Order creation fails server-side
- **WHEN** the order creation request fails
- **THEN** the checkout shows a generic retry error, the cart remains in the aside, and no confirmation screen is shown

### Verification checklist

- [ ] Pre-filled checkout for authenticated shoppers — scenarios below stay green
- [ ] Saved-address selection at checkout — scenarios below stay green
- [ ] Guest cart binds on login — scenarios below stay green
- [ ] Guest checkout unchanged — scenarios below stay green
- [ ] Checkout form reveal scrolls into view and moves focus — scenarios below stay green
- [ ] Checkout confirmation reflects payment preference outcome truthfully — scenarios below stay green

