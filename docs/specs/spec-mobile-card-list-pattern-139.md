---
spec_id: mobile-card-list-pattern-139
title: Mobile Card List Pattern
status: implemented
created: 2026-09-16
---

# Spec: Mobile Card List Pattern (mobile-card-list-pattern-139)

## Purpose

Shared mobile card-list pattern for manager screens that switch from a table layout to a vertical card list below the `lg` breakpoint (1024 px): card container styling, list stacking, and pagination visibility. Consumed by the cash screens (Cash Shifts, Cash Reconciliation), sales history, and the dashboard stock-alerts and recent-movements widgets, so each page does not restate the styling boilerplate (mirrors `spec-shared-pager-navigation-102`).

## Design

Extracted 2026-09-16 from the verbatim styling and pagination requirements previously duplicated across `cash-screens-mobile-027`, `dashboard-recent-movements-mobile-045`, `dashboard-stock-alerts-mobile-046`, and `sales-history-mobile-093`. Page-specific card content structure and actions remain owned by the consuming page specs, which cross-reference this spec for styling.

## Acceptance criteria

### Requirement: Mobile card list uses vertical stacking
Each consuming screen's mobile card list SHALL use a vertical flex layout with a consistent gap of 0.75rem (gap-3) between cards, rendered below the `lg` breakpoint (1024 px) in place of the table layout.

#### Scenario: Card list uses vertical stacking
- **WHEN** a consuming screen renders its mobile card list
- **THEN** cards are stacked vertically with a gap of 0.75rem (gap-3)

#### Scenario: Table layout does not render on mobile
- **WHEN** the viewport is narrower than 1024 px
- **THEN** the consuming screen renders the card list
- **AND** the table layout does not render

### Requirement: Card has rounded border container
Each card in the pattern SHALL have a rounded-xl border container with `surface-container-lowest` background and 1rem padding (p-4), matching the dashboard alert card pattern.

#### Scenario: Card has rounded border container
- **WHEN** a card in a consuming screen's mobile card list renders
- **THEN** it has a rounded-xl border with surface-container-lowest background and 1rem padding

### Requirement: Pagination is visible for both table and card list
The consuming screen's pagination controls (page indicator, Anterior/Siguiente buttons) SHALL be visible and functional regardless of whether the table or card-list view is active.

#### Scenario: Pagination visible on mobile card list
- **WHEN** the viewport is narrower than 1024 px and the card list is displayed
- **THEN** the pagination footer appears below the card list

#### Scenario: Pagination visible on desktop table
- **WHEN** the viewport is 1024 px or wider and the table is displayed
- **THEN** the pagination footer appears below the table

### Verification checklist

- [ ] Mobile card list uses vertical stacking — scenarios below stay green
- [ ] Card has rounded border container — scenarios below stay green
- [ ] Pagination is visible for both table and card list — scenarios below stay green
