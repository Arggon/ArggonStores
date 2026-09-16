---
spec_id: cash-screens-mobile-027
title: Cash Screens Mobile
status: implemented
created: 2026-09-16
---

# Spec: Cash Screens Mobile (cash-screens-mobile-027)

## Purpose

# cash-screens-mobile Specification

Responsive mobile card-list layout for the Cash Shifts and Cash Reconciliation manager screens, covering card content structure, action buttons, header responsiveness, and pagination.

## Design

Migrated verbatim from `openspec/specs/cash-screens-mobile/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`cash-screens-mobile` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Cash screens fit the viewport without lateral scrolling
The Cash Shifts and Cash Reconciliation pages SHALL fit within the viewport width at common mobile sizes (from 360 px up) without horizontal scrolling, by switching from a table layout to a card-list layout below the `lg` breakpoint (1024 px).

#### Scenario: Cash Shifts mobile renders card list instead of table
- **WHEN** the viewport is narrower than 1024 px on the Cash Shifts page
- **THEN** the shift list renders as a vertical card list
- **AND** the table layout does not render

#### Scenario: Cash Reconciliation mobile renders card list instead of table
- **WHEN** the viewport is narrower than 1024 px on the Cash Reconciliation page
- **THEN** the shift list renders as a vertical card list
- **AND** the table layout does not render

#### Scenario: Desktop renders table instead of card list
- **WHEN** the viewport is 1024 px or wider on either cash screen
- **THEN** the shift list renders as a table
- **AND** the card-list layout does not render

### Requirement: Cash Shift card content structure
Each Cash Shift card SHALL display the cashier name with initials avatar, status badge, opening and closing timestamps, opening balance, expected balance, closing balance, difference (color-coded), and a view-report action button.

#### Scenario: Card displays cashier identity and status
- **WHEN** a cash shift renders as a card
- **THEN** the card shows the cashier initials avatar and name on the first line
- **AND** the status badge (Abierto or Cerrado) appears on the same line, aligned to the right

#### Scenario: Card displays shift timestamps
- **WHEN** a cash shift renders as a card
- **THEN** the opening timestamp is displayed below the cashier name
- **AND** the closing timestamp is displayed below the opening timestamp (or "-" if not yet closed)

#### Scenario: Card displays balance amounts
- **WHEN** a cash shift renders as a card
- **THEN** the opening balance, expected balance, and closing balance are displayed in a three-column row with labels

#### Scenario: Card displays difference with color coding
- **WHEN** a cash shift renders as a card
- **THEN** the difference amount is displayed with positive values in `primary` color and negative values in `error` color
- **AND** a zero or missing difference displays as "-" in muted text

#### Scenario: Card opens shift report on tap
- **WHEN** a user taps the view-report button on a cash shift card
- **THEN** the shift report modal opens for that shift

### Requirement: Cash Reconciliation card content structure
Each Cash Reconciliation card SHALL display the cashier name with initials avatar, status badge, opening and closing timestamps, expected balance, declared closing balance, difference (color-coded), and approve/adjust action buttons.

#### Scenario: Card displays cashier identity and pending status
- **WHEN** a reconciliation shift renders as a card
- **THEN** the card shows the cashier initials avatar and name on the first line
- **AND** the "Pendiente" badge appears on the same line, aligned to the right

#### Scenario: Card displays shift timestamps
- **WHEN** a reconciliation shift renders as a card
- **THEN** the opening timestamp is displayed below the cashier name
- **AND** the closing timestamp is displayed below the opening timestamp (or "-" if not yet closed)

#### Scenario: Card displays balance amounts
- **WHEN** a reconciliation shift renders as a card
- **THEN** the expected balance and declared closing balance are displayed in a two-column row with labels

#### Scenario: Card displays difference with color coding
- **WHEN** a reconciliation shift renders as a card
- **THEN** the difference amount is displayed with positive values in `primary` color and negative values in `error` color
- **AND** a zero or missing difference displays as "-" in muted text

### Requirement: Reconciliation card action buttons
Each Reconciliation card SHALL include a footer row with approve and adjust action buttons. The approve flow SHALL support inline confirmation.

#### Scenario: Card shows approve and adjust buttons
- **WHEN** a reconciliation card renders for a pending shift and no inline confirmation is active
- **THEN** the card shows an "Aprobar" button and an "Ajustar" button

#### Scenario: Card shows inline approve confirmation
- **WHEN** a user taps the approve button on a reconciliation card
- **THEN** the approve and adjust buttons are replaced with a confirmation prompt ("¿Aprobar este cierre?"), a "No" button, and a "Sí" button

#### Scenario: Approve button confirms approval
- **WHEN** a user taps "Sí" in the inline confirmation
- **THEN** the shift is approved and the card list refreshes

#### Scenario: Cancel button dismisses confirmation
- **WHEN** a user taps "No" in the inline confirmation
- **THEN** the inline confirmation is dismissed and the approve/adjust buttons reappear

#### Scenario: Adjust button opens adjust modal
- **WHEN** a user taps the adjust button on a reconciliation card
- **THEN** the adjust shift modal opens for that shift

### Requirement: Cash screen headers are responsive on mobile
The page title and filter controls SHALL stack vertically on narrow viewports to remain fully visible and usable without horizontal overflow.

#### Scenario: Cash Shifts header stacks on mobile
- **WHEN** the viewport is narrower than the `lg` breakpoint (1024 px) on the Cash Shifts page
- **THEN** the title and date filter fields stack vertically
- **AND** no horizontal overflow occurs

#### Scenario: Cash Reconciliation header stacks on mobile
- **WHEN** the viewport is narrower than the `lg` breakpoint (1024 px) on the Cash Reconciliation page
- **THEN** the title stacks vertically above the content area
- **AND** no horizontal overflow occurs

### Requirement: Cash card list spacing and container
The mobile card list SHALL use a vertical flex layout with consistent gap between cards. Each card SHALL have a rounded border container with surface background matching the existing Dashboard alert card pattern.

#### Scenario: Card list uses vertical stacking
- **WHEN** a cash screen renders its mobile card list
- **THEN** cards are stacked vertically with a gap of 0.75rem (gap-3)

#### Scenario: Card has rounded border container
- **WHEN** a cash card renders
- **THEN** it has a rounded-xl border with surface-container-lowest background and 1rem padding

### Requirement: Cash card list pagination is visible on mobile
The pagination controls (page indicator, Anterior/Siguiente buttons) SHALL be visible and functional below the card list on mobile.

#### Scenario: Pagination visible on mobile card list
- **WHEN** the viewport is narrower than 1024 px and the card list is displayed
- **THEN** the pagination footer appears below the card list

#### Scenario: Pagination visible on desktop table
- **WHEN** the viewport is 1024 px or wider and the table is displayed
- **THEN** the pagination footer appears below the table

### Verification checklist

- [ ] Cash screens fit the viewport without lateral scrolling — scenarios below stay green
- [ ] Cash Shift card content structure — scenarios below stay green
- [ ] Cash Reconciliation card content structure — scenarios below stay green
- [ ] Reconciliation card action buttons — scenarios below stay green
- [ ] Cash screen headers are responsive on mobile — scenarios below stay green
- [ ] Cash card list spacing and container — scenarios below stay green
- [ ] Cash card list pagination is visible on mobile — scenarios below stay green

