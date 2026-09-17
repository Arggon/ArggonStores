---
spec_id: cash-screens-mobile-027
title: Cash Screens Mobile
status: implemented
created: 2026-09-16
---

# Spec: Cash Screens Mobile (cash-screens-mobile-027)

## Purpose

Responsive mobile card-list layout for the Cash Shifts and Cash Reconciliation manager screens, covering card content structure, action buttons, header responsiveness, and pagination. The shift data, reconciliation rules, and authorization behind these screens are owned by `cash-management-026`.

## Synopsis

Below the `lg` breakpoint (1024 px) the Cash Shifts and Cash Reconciliation pages render each shift as a vertical card — cashier identity with initials avatar, status badge, timestamps, balances, and a color-coded difference — and never render the table; at 1024 px and wider only the table renders. Reconciliation cards carry approve and adjust actions, with an inline "¿Aprobar este cierre?" confirmation before approving. Page titles and filter controls stack vertically on narrow viewports so neither screen scrolls horizontally. Card styling and mobile pagination behavior are owned by `mobile-card-list-pattern-139`.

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

#### Scenario: Approval fails
- **WHEN** approving a shift fails (for example the shift was reconciled by someone else in the meantime)
- **THEN** an error toast is shown and the card list keeps its current state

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
Card styling per spec-mobile-card-list-pattern-139 (vertical stacking, rounded-xl border container, surface background, gap).

### Requirement: Cash card list pagination is visible on mobile
Pagination visibility and behavior per spec-mobile-card-list-pattern-139 (pager visible below the card list on mobile and below the table on desktop).

### Verification checklist

- [ ] Cash screens fit the viewport without lateral scrolling — scenarios below stay green
- [ ] Cash Shift card content structure — scenarios below stay green
- [ ] Cash Reconciliation card content structure — scenarios below stay green
- [ ] Reconciliation card action buttons — scenarios below stay green
- [ ] Cash screen headers are responsive on mobile — scenarios below stay green
- [ ] Cash card list spacing and container — per spec-mobile-card-list-pattern-139
- [ ] Cash card list pagination is visible on mobile — per spec-mobile-card-list-pattern-139

