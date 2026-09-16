---
spec_id: dashboard-stock-alerts-mobile-046
title: Dashboard Stock Alerts and Recent Movements Mobile
status: implemented
created: 2026-09-16
---

# Spec: Dashboard Stock Alerts and Recent Movements Mobile (dashboard-stock-alerts-mobile-046)

## Purpose

Make the dashboard's two dense widgets — critical stock alerts and "Movimientos Recientes" — readable on phones by replacing their desktop table layouts with card lists below the `lg` breakpoint, eliminating horizontal scrolling. Scope covers the mobile rendering and card content of these two widgets only; the alerts data, grouping, and desktop widget behavior are owned by `inventory-alerts-table-055`, card container styling by `mobile-card-list-pattern-139`, and the restock link target by `restock-deep-link-091`.

_Absorbs `dashboard-recent-movements-mobile-045` (dashboard recent movements mobile), consolidated 2026-09-16 — same dashboard page, one mobile spec._

## Synopsis

Below 1024 px, each stock-alert group SHALL render its items as a vertical card list and the alert table SHALL NOT render; at 1024 px and wider only the table SHALL render. Each alert card SHALL show the product name in bold with category and barcode in muted text, the `current / minimum` stock ratio as a badge, and a "Reabastecer" link to `/inventory/products?productId={ProductId}`; no per-item status badge SHALL appear because the group header names the alert type. Below 1024 px each recent movement SHALL render as a card showing product name and type badge, formatted signed quantity and user name, and formatted date; at 1024 px and wider movements SHALL render only as a table. Movement cards SHALL reuse the alert-card container styling per `mobile-card-list-pattern-139`, and the "No hay movimientos recientes" empty state SHALL render in both layouts.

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

### Requirement: Dashboard data load failure leaves widgets unloaded
If the dashboard stats request fails, the two widgets SHALL NOT render stale or partial card/table data; failure handling is owned by `inventory-alerts-table-055` (stats load failure keeps the dashboard in its loading state).

#### Scenario: Stats request fails
- **WHEN** `DashboardService.GetStatsAsync` throws while the dashboard loads
- **THEN** no alert cards, alert tables, movement cards, or movement tables render
- **AND** the failure is logged as a warning by the dashboard page

### Verification checklist

- [ ] Mobile card layout for stock alerts — scenarios below stay green
- [ ] Alert card content structure — scenarios below stay green
- [ ] Alert card list spacing and container — per spec-mobile-card-list-pattern-139
- [ ] Mobile card layout for recent movements — scenarios below stay green
- [ ] Movement card content structure — scenarios below stay green
- [ ] Movement card visual consistency with alerts — per spec-mobile-card-list-pattern-139
- [ ] Recent movements empty state renders in both layouts — scenarios below stay green
- [ ] Dashboard data load failure leaves widgets unloaded — scenarios below stay green

