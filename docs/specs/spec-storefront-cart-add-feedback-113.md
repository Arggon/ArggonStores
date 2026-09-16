---
spec_id: storefront-cart-add-feedback-113
title: Storefront Cart Add Feedback
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Add Feedback (storefront-cart-add-feedback-113)

## Purpose

# storefront-cart-add-feedback Specification

Governs how the storefront confirms to the shopper that a product was added to the cart: a visible, automatically-dismissing success toast driven by a centralized toast service — the toast itself being the screen-reader announcement — alongside the existing cart badge update and the cart live region's cart-state announcements.

## Design

Migrated verbatim from `openspec/specs/storefront-cart-add-feedback/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-cart-add-feedback` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Visible success feedback when adding to cart
The storefront SHALL present a visible, automatically-dismissing toast notification when a shopper successfully adds a product to the cart. The toast SHALL be rendered by a centralized toast service (registered in dependency injection) using the existing Toast component, and SHALL NOT replace the cart badge count update. The visible toast SHALL be the single live-channel announcer of the success feedback: for success and informational toasts it SHALL carry status semantics (polite), and the message SHALL be exposed to assistive technology through exactly one live channel. The persistent cart live region SHALL continue announcing cart state (item count, synchronization status, error alerts) but SHALL NOT repeat the text of a toast shown at the same time. Alert (assertive) semantics SHALL be reserved for error toasts.

#### Scenario: Shopper adds a unit product
- **WHEN** a shopper clicks the add button on a unit-priced product in the storefront
- **THEN** a success toast becomes visible confirming the product was added to the cart, in addition to the existing cart badge update

#### Scenario: Shopper adds a weight product
- **WHEN** a shopper confirms a quantity in the weight entry modal for a weight-priced product
- **THEN** a success toast becomes visible confirming the product was added to the cart

#### Scenario: Toast is announced to assistive technology
- **WHEN** a success toast is displayed
- **THEN** the visible toast itself carries status semantics (`role="status"`, polite), the message is exposed through exactly one live channel, and the persistent cart live region does not contain the toast text

#### Scenario: Error toasts keep assertive semantics
- **WHEN** a toast of error severity is displayed through the Toast component
- **THEN** the visible toast carries alert semantics (`role="alert"`, assertive)

### Requirement: Toast service is centralized
The storefront SHALL trigger add-to-cart toasts through a centralized toast service registered in dependency injection, rather than per-page toast state. Existing toast usage outside the storefront MUST NOT be modified by this requirement. The service SHALL bound the configured toast duration to a supported range of two (2) to ten (10) seconds; a configured duration of zero or less SHALL mean a persistent toast that closes only through explicit dismissal.

#### Scenario: Multiple rapid additions
- **WHEN** a shopper adds two products in quick succession
- **THEN** each addition produces its own toast (or replaces the current one coherently) without visual glitches or duplicated announcements

#### Scenario: Toast auto-dismisses
- **WHEN** a success toast is displayed and the shopper performs no further action
- **THEN** the toast dismisses itself automatically after its configured duration (bounded to the supported range) and its announcement is no longer present

#### Scenario: Configured duration is out of bounds
- **WHEN** the service is asked to show a toast with a positive duration above ten seconds or below two seconds
- **THEN** the toast is dismissed according to the nearest bound of the supported range instead of the raw value

#### Scenario: Non-positive duration is persistent
- **WHEN** the service is asked to show a toast with a duration of zero or less
- **THEN** the toast remains visible until the shopper dismisses it or leaves the page, and does not auto-dismiss

### Verification checklist

- [ ] Visible success feedback when adding to cart — scenarios below stay green
- [ ] Toast service is centralized — scenarios below stay green

