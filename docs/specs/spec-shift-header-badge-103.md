---
spec_id: shift-header-badge-103
title: Shift Header Badge
status: implemented
created: 2026-09-16
---

# Spec: Shift Header Badge (shift-header-badge-103)

## Purpose

Give the cashier a persistent, always-visible shift status anchor in the POS header bar, on every viewport, with the shift actions (pay in, pay out, close shift) one tap away. This spec owns the badge and its popover; the responsive sidebar variant is owned by `pos-shift-modals-079`, and the shift lifecycle the actions trigger is owned by `cash-management-026`.

## Synopsis

The POS header always shows a tappable shift badge: with an open shift it shows a stable indicator and the expected balance; with no shift open it renders in a no-shift state whose popover offers the open-shift action. Tapping the badge with an open shift opens a popover with Pay In, Pay Out, and Close Shift, which closes on outside click or when an action opens the corresponding modal or screen. The badge reflects the current shift state in real time, updating after sales, cash movements, shift open, and shift close.

## Acceptance criteria

### Requirement: Shift status badge in POS header
The POS header SHALL display a shift status indicator visible on all viewports.

#### Scenario: No shift is open
- **WHEN** the cashier has no open shift
- **THEN** the header SHALL still render the badge tappable
- **THEN** tapping it SHALL open a popover stating no shift is open with an "Abrir Turno" action that triggers the open shift flow

*Note:* an earlier revision specified a pulsing indicator and no-shift text on the badge itself; the shipped implementation renders the badge button without visible content in this state and surfaces the no-shift messaging in the popover. The requirement above records the real behavior; closing that visual gap is tracked separately.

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

#### Scenario: Shift state cannot be loaded
- **WHEN** the current shift query fails while the badge loads its state
- **THEN** the badge SHALL fall back to the no-shift state instead of crashing or blocking the header

### Verification checklist

- [ ] Shift status badge in POS header — scenarios below stay green
- [ ] Shift action popover — scenarios below stay green
- [ ] Badge integrates with existing shift data — scenarios below stay green

