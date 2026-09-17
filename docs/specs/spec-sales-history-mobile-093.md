---
spec_id: sales-history-mobile-093
title: Sales History Mobile
status: implemented
created: 2026-09-16
---

# Spec: Sales History Mobile (sales-history-mobile-093)

## Purpose

The Sales History page (`/inventory/sales-history`) is the manager's record of past transactions; on phones its seven-column table was unreadable. This capability gives it a responsive layout: card lists below the `lg` breakpoint, the table above it, plus a mobile-usable search/filter header. Card container styling is owned by `mobile-card-list-pattern-139` and pager markup by `shared-pager-navigation-102`; voiding and reprint behavior is owned by the sales/POS specs, not here.

## Synopsis

Below 1024 px the sales list SHALL render as a vertical card list and the table SHALL NOT render; at 1024 px and wider only the table SHALL render. Each sales card SHALL show the receipt number (bold) with the status badge (Completada/Anulada), the cashier in muted text, the payment-method badge, the total prominently, and the formatted date; voided sales SHALL render at reduced opacity with a strikethrough total. Tapping a card SHALL open the sale detail modal; the footer print and void buttons of a non-voided card SHALL act without also opening the modal (voided cards show no action buttons). The search input SHALL span the full width below 1024 px with the date filters stacked. If loading sales fails, the failure SHALL be logged at warning level and the page SHALL keep whatever list it already had rather than showing an error-free empty state as if it were fresh data.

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

### Requirement: Sales data load failure keeps prior list and logs
If loading the sales page fails, the page SHALL log the failure at warning level and SHALL NOT replace an existing list with a false "no sales" empty state.

#### Scenario: Sales request fails
- **WHEN** `SaleService.GetSalesAsync` or `GetSalesStatsAsync` throws (network or API error)
- **THEN** the exception is logged as a warning with the requested page number
- **AND** the previously loaded sales list remains displayed unchanged

### Requirement: Sales card list spacing and container
Card styling per `spec-mobile-card-list-pattern-139` (vertical stacking, rounded-xl border container, surface background, gap).

### Requirement: Search and filter header is responsive on mobile
The search input and date filter fields SHALL be fully visible and usable on mobile without horizontal overflow. The search input SHALL expand to full width on narrow viewports, and the filter fields SHALL stack below the title.

#### Scenario: Search input is full-width on mobile
- **WHEN** the viewport is narrower than the `lg` breakpoint (1024 px)
- **THEN** the search input field spans the full available width

#### Scenario: Filter fields stack vertically on mobile
- **WHEN** the viewport is narrower than the `lg` breakpoint (1024 px)
- **THEN** the date filter fields stack vertically below the search input
- **AND** no horizontal overflow occurs

> **Aligned 2026-09-17 (task-issue-16):** the header switches at the same
> `lg` (1024 px) breakpoint as the card-list/table swap, per imported issue
> #16 ("Mobile (< 1024px): search input goes full-width; filters stack
> vertically"), replacing the earlier `md` (768 px) wording so the whole
> page responds at one breakpoint.

### Requirement: Pagination is shared between table and card list
Pagination visibility and behavior is owned by `spec-shared-pager-navigation-102` (pager visible below the card list on mobile and below the table on desktop).

> **Known gap (recorded per ADR-0001, rule 3):** Sales History currently renders its
> own inline Anterior/Siguiente pagination markup instead of the shared `PagerNav`
> component; migrating it to `PagerNav` is a candidate follow-up for
> `shared-pager-navigation-102` scope.

### Verification checklist

- [ ] Sales history table fits the viewport without lateral scrolling — scenarios below stay green
- [ ] Sales card content structure — scenarios below stay green
- [ ] Sales card action buttons — scenarios below stay green
- [ ] Sales data load failure keeps prior list and logs — scenarios below stay green
- [ ] Sales card list spacing and container — per spec-mobile-card-list-pattern-139
- [ ] Search and filter header is responsive on mobile — scenarios below stay green
- [ ] Pagination is shared between table and card list — per spec-shared-pager-navigation-102

