---
spec_id: shift-onboarding-104
title: Shift Onboarding
status: implemented
created: 2026-09-16
---

# Spec: Shift Onboarding (shift-onboarding-104)

## Purpose

# shift-onboarding Specification

TBD

## Design

Migrated verbatim from `openspec/specs/shift-onboarding/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`shift-onboarding` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Verification checklist

- [ ] Onboarding overlay when no shift is open — scenarios below stay green
- [ ] Onboarding overlay responsive design — scenarios below stay green

