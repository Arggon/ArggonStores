---
spec_id: shift-onboarding-104
title: Shift Onboarding
status: implemented
created: 2026-09-16
---

# Spec: Shift Onboarding (shift-onboarding-104)

## Purpose

Prevent cash sales without an open register: a cashier landing on the POS with no open shift gets a full-screen onboarding overlay that explains why a shift is needed and offers a single path to open one, so the cart and product search are unreachable until the register is operational. This spec owns the overlay; the modal it opens is owned by `pos-shift-modals-079` and the shift lifecycle by `cash-management-026`.

## Synopsis

When the POS screen loads and the cashier has no open shift, it renders a blocking overlay ("Abrí tu turno para empezar") with a title, a short description, and a single prominent "Abrir Turno" button. The POS cart, product search, and checkout panel are not rendered while the overlay is up, so they cannot be interacted with. Opening a shift removes the overlay and reveals the full POS interface. The overlay layout adapts to the viewport, with a mobile-optimized layout below 768 px and a centered layout on desktop.

## Acceptance criteria

### Requirement: Onboarding overlay when no shift is open
The POS screen SHALL display a prominent onboarding overlay when no shift is open, guiding the cashier to open one before proceeding.

#### Scenario: Overlay displays on empty shift state
- **WHEN** the cashier accesses the POS and has no open shift
- **THEN** the POS screen SHALL display an overlay with a title, description, and a call-to-action button to open a shift

#### Scenario: Overlay blocks POS usage
- **WHEN** the onboarding overlay is displayed
- **THEN** the cashier SHALL NOT be able to interact with the cart or product search until a shift is opened

#### Scenario: Overlay dismisses after shift opens
- **WHEN** the cashier opens a shift from the overlay
- **THEN** the overlay SHALL disappear and the full POS interface SHALL become available

#### Scenario: Overlay content
- **WHEN** the overlay is rendered
- **THEN** it SHALL display a title indicating the cashier must open a shift
- **THEN** it SHALL display a brief description explaining why a shift is needed
- **THEN** it SHALL display a single prominent button to open the shift

### Requirement: Onboarding overlay responsive design
The onboarding overlay SHALL adapt to the viewport size.

#### Scenario: Mobile overlay layout
- **WHEN** the overlay is displayed on a viewport narrower than 768px
- **THEN** the overlay SHALL use a mobile-optimized layout with appropriate spacing and touch targets

#### Scenario: Desktop overlay layout
- **WHEN** the overlay is displayed on a viewport 768px or wider
- **THEN** the overlay SHALL use a centered layout appropriate for desktop interaction

#### Scenario: Shift state still loading
- **WHEN** the POS screen is displayed while the current shift query is still in flight
- **THEN** neither the overlay nor the POS interface SHALL be shown until the shift state resolves

#### Scenario: Shift state cannot be loaded
- **WHEN** the current shift query fails while the POS screen loads
- **THEN** the screen SHALL treat the failure as "no open shift" and SHALL show the onboarding overlay rather than the POS interface

### Verification checklist

- [ ] Onboarding overlay when no shift is open — scenarios below stay green
- [ ] Onboarding overlay responsive design — scenarios below stay green

