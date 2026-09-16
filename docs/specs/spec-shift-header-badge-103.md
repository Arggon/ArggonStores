---
spec_id: shift-header-badge-103
title: Shift Header Badge
status: implemented
created: 2026-09-16
---

# Spec: Shift Header Badge (shift-header-badge-103)

## Purpose

# shift-header-badge Specification

TBD

## Design

Migrated verbatim from `openspec/specs/shift-header-badge/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`shift-header-badge` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Shift status badge in POS header
The POS header SHALL display a shift status indicator visible on all viewports.

#### Scenario: No shift is open
- **WHEN** the cashier has no open shift
- **THEN** the header SHALL display a badge with a pulsing indicator and text indicating no shift is open
- **THEN** the badge SHALL be tappable to trigger the open shift flow

#### Scenario: Shift is open
- **WHEN** the cashier has an open shift
- **THEN** the header SHALL display a badge with a stable indicator and the expected balance
- **THEN** the badge SHALL be tappable to reveal a popover with shift actions

#### Scenario: Badge visibility across viewports
- **WHEN** the POS is rendered on any viewport (mobile, tablet, desktop)
- **THEN** the shift badge SHALL be visible in the header bar

### Requirement: Shift action popover
When the shift badge is tapped with an open shift, a popover SHALL appear with available actions.

#### Scenario: Popover displays shift actions
- **WHEN** the cashier taps the shift badge while a shift is open
- **THEN** a popover SHALL appear with options for Pay In, Pay Out, and Close Shift

#### Scenario: Popover dismisses on outside click
- **WHEN** the popover is open and the cashier taps outside of it
- **THEN** the popover SHALL close

#### Scenario: Pay In action from popover
- **WHEN** the cashier selects Pay In from the popover
- **THEN** the popover SHALL close and the Pay In modal SHALL open

#### Scenario: Pay Out action from popover
- **WHEN** the cashier selects Pay Out from the popover
- **THEN** the popover SHALL close and the Pay Out modal SHALL open

#### Scenario: Close Shift action from popover
- **WHEN** the cashier selects Close Shift from the popover
- **THEN** the popover SHALL close and the Close Shift screen SHALL open

### Requirement: Badge integrates with existing shift data
The badge SHALL display real-time shift data from the current shift state.

#### Scenario: Badge reflects current shift balance
- **WHEN** a sale is completed or a cash movement is recorded
- **THEN** the badge SHALL update to reflect the new expected balance

#### Scenario: Badge updates when shift opens
- **WHEN** a shift is opened
- **THEN** the badge SHALL transition from the "no shift" state to the "shift open" state

#### Scenario: Badge updates when shift closes
- **WHEN** a shift is closed
- **THEN** the badge SHALL transition from the "shift open" state to the "no shift" state

### Verification checklist

- [ ] Shift status badge in POS header — scenarios below stay green
- [ ] Shift action popover — scenarios below stay green
- [ ] Badge integrates with existing shift data — scenarios below stay green

