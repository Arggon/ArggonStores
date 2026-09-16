---
spec_id: dashboard-stock-alerts-mobile-046
title: Dashboard Stock Alerts Mobile
status: implemented
created: 2026-09-16
---

# Spec: Dashboard Stock Alerts Mobile (dashboard-stock-alerts-mobile-046)

## Purpose

# dashboard-stock-alerts-mobile Specification

Defines how the dashboard stock alerts section adapts to mobile viewports by replacing the table layout with a card-based list, eliminating horizontal scrolling.

## Design

Migrated verbatim from `openspec/specs/dashboard-stock-alerts-mobile/spec.md` during the OpenSpec →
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

### Requirement: Card list spacing and container
Each alert group's card list SHALL use a vertical flex layout with consistent gap between cards. Each card SHALL have a rounded border container with surface background.

#### Scenario: Card list uses vertical stacking
- **WHEN** an alert group renders its mobile card list
- **THEN** cards are stacked vertically with a gap of 0.75rem (gap-3)

#### Scenario: Card has rounded border container
- **WHEN** an alert card renders
- **THEN** it has a rounded-xl border with surface-container-lowest background and 1rem padding

### Verification checklist

- [ ] Mobile card layout for stock alerts — scenarios below stay green
- [ ] Alert card content structure — scenarios below stay green
- [ ] Card list spacing and container — scenarios below stay green

