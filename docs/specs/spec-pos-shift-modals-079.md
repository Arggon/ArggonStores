---
spec_id: pos-shift-modals-079
title: POS Shift Modals
status: implemented
created: 2026-09-16
---

# Spec: POS Shift Modals (pos-shift-modals-079)

## Purpose

# pos-shift-modals Specification

TBD

## Design

Migrated verbatim from `openspec/specs/pos-shift-modals/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`pos-shift-modals` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Full-screen modals on mobile viewports
The OpenShiftModal and CashMovementModal SHALL render as full-screen sheets on viewports narrower than 768px.

#### Scenario: OpenShiftModal on mobile
- **WHEN** the cashier triggers the open shift modal on a viewport narrower than 768px
- **THEN** the modal SHALL render full-screen with a back button, large input field, and prominent action button

#### Scenario: CashMovementModal on mobile
- **WHEN** the cashier triggers a pay-in or pay-out modal on a viewport narrower than 768px
- **THEN** the modal SHALL render full-screen with a large amount input and prominent action button

#### Scenario: Modals on desktop
- **WHEN** the cashier triggers a modal on a viewport 768px or wider
- **THEN** the modal SHALL render as a centered dialog with the current design

#### Scenario: Modal transition between viewports
- **WHEN** the viewport size changes while a modal is open
- **THEN** the modal SHALL adapt its layout to the new viewport size

### Requirement: CloseShiftScreen mobile adjustments
The CloseShiftScreen SHALL provide appropriate padding and touch targets on mobile viewports.

#### Scenario: CloseShiftScreen on mobile
- **WHEN** the close shift screen is displayed on a viewport narrower than 768px
- **THEN** the screen SHALL have appropriate padding for mobile devices
- **THEN** all interactive elements SHALL meet minimum touch target size of 48x48px

#### Scenario: CloseShiftScreen on desktop
- **WHEN** the close shift screen is displayed on a viewport 768px or wider
- **THEN** the screen SHALL maintain the current centered layout

### Requirement: Sidebar shift status desktop-only
The CheckoutShiftStatus component in the sidebar SHALL be simplified and restricted to desktop viewports.

#### Scenario: Sidebar status on desktop
- **WHEN** the POS is displayed on a viewport 768px or wider
- **THEN** the sidebar SHALL display a simplified shift status showing time and expected balance
- **THEN** the sidebar status SHALL NOT include action buttons (those are in the header popover)

#### Scenario: Sidebar status on mobile
- **WHEN** the POS is displayed on a viewport narrower than 768px
- **THEN** the sidebar shift status component SHALL NOT be displayed
- **THEN** the header badge SHALL be the primary shift status indicator

### Verification checklist

- [ ] Full-screen modals on mobile viewports — scenarios below stay green
- [ ] CloseShiftScreen mobile adjustments — scenarios below stay green
- [ ] Sidebar shift status desktop-only — scenarios below stay green

