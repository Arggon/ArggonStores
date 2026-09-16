---
spec_id: sales-history-mobile-093
title: Sales History Mobile
status: implemented
created: 2026-09-16
---

# Spec: Sales History Mobile (sales-history-mobile-093)

## Purpose

# sales-history-mobile Specification

Provides a responsive mobile layout for the Sales History page, switching from a table view to a card-list view on smaller screens to ensure usability and readability across all device sizes.

## Design

Migrated verbatim from `openspec/specs/sales-history-mobile/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`sales-history-mobile` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Sales history table fits the viewport without lateral scrolling
The Sales History page SHALL fit within the viewport width at common mobile sizes (from 360 px up) without horizontal scrolling, by switching from a table layout to a card-list layout below the `lg` breakpoint (1024 px).

#### Scenario: Mobile renders card list instead of table
- **WHEN** the viewport is narrower than 1024 px
- **THEN** the sales list renders as a vertical card list
- **AND** the table layout does not render

#### Scenario: Desktop renders table instead of card list
- **WHEN** the viewport is 1024 px or wider
- **THEN** the sales list renders as a table
- **AND** the card-list layout does not render

### Requirement: Sales card content structure
Each sales card SHALL display the receipt number, cashier name, sale status badge, payment method badge, total amount, and formatted date. The card SHALL provide tappable interaction to open the sale detail modal and action buttons for reprint and void.

#### Scenario: Card displays sale identification
- **WHEN** a sale renders as a card
- **THEN** the card shows the receipt number in bold on the first line
- **AND** the sale status badge (Completada or Anulada) appears on the same line, aligned to the right

#### Scenario: Card displays cashier and payment method
- **WHEN** a sale renders as a card
- **THEN** the cashier name appears below the receipt number in muted text
- **AND** the payment method badge (Efectivo or Tarjeta) appears on a separate line

#### Scenario: Card displays total and date
- **WHEN** a sale renders as a card
- **THEN** the total amount is displayed prominently (bold, on its own line)
- **AND** the formatted sale date appears below the total in muted text

#### Scenario: Card opens sale detail on tap
- **WHEN** a user taps anywhere on a sale card
- **THEN** the sale detail modal opens for that sale

#### Scenario: Voided sale visual treatment
- **WHEN** a sale has status "Voided"
- **THEN** the entire card renders with reduced opacity (opacity-60)
- **AND** the total amount is displayed with a strikethrough style

### Requirement: Sales card action buttons
Each sales card SHALL include a footer row with action buttons. Non-voided sales SHALL show a print button and a void button. Voided sales SHALL show no action buttons.

#### Scenario: Non-voided card shows print and void buttons
- **WHEN** a sale card renders for a non-voided sale
- **THEN** the card shows a print button (reimprimir recibo) and a void button (Anular)

#### Scenario: Voided card shows no action buttons
- **WHEN** a sale card renders for a voided sale
- **THEN** the card shows no action buttons

#### Scenario: Print button triggers reprint
- **WHEN** a user taps the print button on a sale card
- **THEN** the receipt reprint action fires for that sale
- **AND** the card tap does not also open the sale detail modal

#### Scenario: Void button triggers void flow
- **WHEN** a user taps the void button on a sale card
- **THEN** the void confirmation flow fires for that sale
- **AND** the card tap does not also open the sale detail modal

### Requirement: Sales card list spacing and container
The mobile card list SHALL use a vertical flex layout with consistent gap between cards. Each card SHALL have a rounded border container with surface background matching the existing Dashboard alert card pattern.

#### Scenario: Card list uses vertical stacking
- **WHEN** the sales history renders its mobile card list
- **THEN** cards are stacked vertically with a gap of 0.75rem (gap-3)

#### Scenario: Card has rounded border container
- **WHEN** a sales card renders
- **THEN** it has a rounded-xl border with surface-container-lowest background and 1rem padding

### Requirement: Search and filter header is responsive on mobile
The search input and date filter fields SHALL be fully visible and usable on mobile without horizontal overflow. The search input SHALL expand to full width on narrow viewports, and the filter fields SHALL stack below the title.

#### Scenario: Search input is full-width on mobile
- **WHEN** the viewport is narrower than the `md` breakpoint (768 px)
- **THEN** the search input field spans the full available width

#### Scenario: Filter fields stack vertically on mobile
- **WHEN** the viewport is narrower than the `md` breakpoint (768 px)
- **THEN** the date filter fields stack vertically below the search input
- **AND** no horizontal overflow occurs

### Requirement: Pagination is shared between table and card list
The pagination controls (page indicator, Anterior/Siguiente buttons) SHALL be visible and functional regardless of whether the table or card-list view is active.

#### Scenario: Pagination visible on mobile card list
- **WHEN** the viewport is narrower than 1024 px and the card list is displayed
- **THEN** the pagination footer appears below the card list

#### Scenario: Pagination visible on desktop table
- **WHEN** the viewport is 1024 px or wider and the table is displayed
- **THEN** the pagination footer appears below the table

### Verification checklist

- [ ] Sales history table fits the viewport without lateral scrolling — scenarios below stay green
- [ ] Sales card content structure — scenarios below stay green
- [ ] Sales card action buttons — scenarios below stay green
- [ ] Sales card list spacing and container — scenarios below stay green
- [ ] Search and filter header is responsive on mobile — scenarios below stay green
- [ ] Pagination is shared between table and card list — scenarios below stay green

