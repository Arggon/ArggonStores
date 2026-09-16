---
spec_id: dashboard-recent-movements-mobile-045
title: Dashboard Recent Movements Mobile
status: implemented
created: 2026-09-16
---

# Spec: Dashboard Recent Movements Mobile (dashboard-recent-movements-mobile-045)

## Purpose

# dashboard-recent-movements-mobile Specification

Defines how the dashboard "Movimientos Recientes" section adapts to mobile viewports by replacing the table layout with a card-based list, eliminating horizontal scrolling.

## Design

Migrated verbatim from `openspec/specs/dashboard-recent-movements-mobile/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`dashboard-recent-movements-mobile` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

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

### Requirement: Card visual consistency with alerts
Movement cards SHALL use the same visual styling as the dashboard stock alert cards: rounded-xl border container with `surface-container-lowest` background and consistent padding.

#### Scenario: Card styling matches alert cards
- **WHEN** a movement card renders
- **THEN** it has a rounded-xl border with `surface-container-lowest` background
- **AND** it uses 1rem padding (p-4)

#### Scenario: Card list uses vertical stacking
- **WHEN** the mobile card list renders
- **THEN** cards are stacked vertically with a consistent gap between them

### Requirement: Empty state renders in both layouts
The "No hay movimientos recientes" empty state message SHALL render correctly in both the mobile card layout and the desktop table layout.

#### Scenario: Empty state on mobile
- **WHEN** there are no recent movements and the viewport is below `lg`
- **THEN** the empty state message "No hay movimientos recientes" is displayed

#### Scenario: Empty state on desktop
- **WHEN** there are no recent movements and the viewport is `lg` or wider
- **THEN** the empty state message "No hay movimientos recientes" is displayed

### Verification checklist

- [ ] Mobile card layout for recent movements — scenarios below stay green
- [ ] Movement card content structure — scenarios below stay green
- [ ] Card visual consistency with alerts — scenarios below stay green
- [ ] Empty state renders in both layouts — scenarios below stay green

