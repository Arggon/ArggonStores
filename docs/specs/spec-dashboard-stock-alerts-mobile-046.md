---
spec_id: dashboard-stock-alerts-mobile-046
title: Dashboard Stock Alerts and Recent Movements Mobile
status: implemented
created: 2026-09-16
---

# Spec: Dashboard Stock Alerts and Recent Movements Mobile (dashboard-stock-alerts-mobile-046)

## Purpose

# dashboard-stock-alerts-mobile Specification

Defines how the dashboard stock alerts and "Movimientos Recientes" (recent movements) sections adapt to mobile viewports by replacing the table layout with card-based lists, eliminating horizontal scrolling.

_Absorbs `dashboard-recent-movements-mobile-045` (dashboard recent movements mobile), consolidated 2026-09-16 — same dashboard page, one mobile spec._

## Design

Migrated verbatim from `openspec/specs/dashboard-stock-alerts-mobile/spec.md` and `openspec/specs/dashboard-recent-movements-mobile/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`dashboard-stock-alerts-mobile` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Mobile card layout for stock alerts
On viewports below the `lg` breakpoint (1024 px), each alert group SHALL render its items as a vertical card list instead of a table. The table layout SHALL only be used on desktop viewports (>= `lg`).

#### Scenario: Mobile renders cards instead of table
- **WHEN** the viewport is narrower than 1024 px
- **THEN** each alert item renders as a card
- **AND** the table layout does not render

#### Scenario: Desktop renders table instead of cards
- **WHEN** the viewport is 1024 px or wider
- **THEN** each alert group renders as a table
- **AND** the card layout does not render

### Requirement: Alert card content structure
Each alert card SHALL display the product name, category and barcode on a single line, the stock ratio as a badge, and a "Reabastecer" link. The card SHALL NOT include a per-item status badge since the group header identifies the alert type.

#### Scenario: Card displays product information
- **WHEN** an alert item renders as a card
- **THEN** the card shows the product name in bold
- **AND** the category name and barcode appear on a second line in muted text

#### Scenario: Card displays stock ratio
- **WHEN** an alert item renders as a card
- **THEN** the card shows the current stock / minimum stock ratio as a badge

#### Scenario: Card provides restock link
- **WHEN** an alert item renders as a card
- **THEN** the card includes a "Reabastecer" link pointing to `/inventory/products?productId={ProductId}`

### Requirement: Alert card list spacing and container
Card styling per spec-mobile-card-list-pattern-139 (vertical stacking, rounded-xl border container, surface background, gap).

### Requirement: Mobile card layout for recent movements
On viewports below the `lg` breakpoint (1024 px), each recent movement SHALL render as a vertical card instead of a table row. The table layout SHALL only be used on desktop viewports (>= `lg`).

#### Scenario: Mobile renders cards instead of table
- **WHEN** the viewport is narrower than 1024 px
- **THEN** each movement item renders as a card
- **AND** the table layout does not render

#### Scenario: Desktop renders table instead of cards
- **WHEN** the viewport is 1024 px or wider
- **THEN** movements render as a table
- **AND** the card layout does not render

### Requirement: Movement card content structure
Each movement card SHALL display the product name and type badge on the first row, the formatted quantity and user name on the second row, and the formatted date on the third row.

#### Scenario: Card displays product name and type badge
- **WHEN** a movement item renders as a card
- **THEN** the card shows the product name in bold on the left
- **AND** the type badge (e.g., Inbound, Outbound, Adjustment) appears on the right with color coding

#### Scenario: Card displays quantity and user
- **WHEN** a movement item renders as a card
- **THEN** the card shows the formatted quantity (with +/- prefix) on the left
- **AND** the user name appears on the right in muted text

#### Scenario: Card displays date
- **WHEN** a movement item renders as a card
- **THEN** the card shows the formatted date in muted text

### Requirement: Movement card visual consistency with alerts
Movement cards SHALL use the same visual styling as the dashboard stock alert cards: rounded-xl border container with `surface-container-lowest` background and consistent padding. Card styling per spec-mobile-card-list-pattern-139.

#### Scenario: Card styling matches alert cards
- **WHEN** a movement card renders
- **THEN** it has a rounded-xl border with `surface-container-lowest` background
- **AND** it uses 1rem padding (p-4)

### Requirement: Recent movements empty state renders in both layouts
The "No hay movimientos recientes" empty state message SHALL render correctly in both the mobile card layout and the desktop table layout.

#### Scenario: Empty state on mobile
- **WHEN** there are no recent movements and the viewport is below `lg`
- **THEN** the empty state message "No hay movimientos recientes" is displayed

#### Scenario: Empty state on desktop
- **WHEN** there are no recent movements and the viewport is `lg` or wider
- **THEN** the empty state message "No hay movimientos recientes" is displayed

### Verification checklist

- [ ] Mobile card layout for stock alerts — scenarios below stay green
- [ ] Alert card content structure — scenarios below stay green
- [ ] Alert card list spacing and container — per spec-mobile-card-list-pattern-139
- [ ] Mobile card layout for recent movements — scenarios below stay green
- [ ] Movement card content structure — scenarios below stay green
- [ ] Movement card visual consistency with alerts — per spec-mobile-card-list-pattern-139
- [ ] Recent movements empty state renders in both layouts — scenarios below stay green

