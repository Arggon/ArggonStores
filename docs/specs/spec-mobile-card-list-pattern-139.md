---
spec_id: mobile-card-list-pattern-139
title: Mobile Card List Pattern
status: implemented
created: 2026-09-16
---

# Spec: Mobile Card List Pattern (mobile-card-list-pattern-139)

## Purpose

Shared mobile card-list pattern for manager screens that switch from a table layout to a vertical card list below the `lg` breakpoint (1024 px): card container styling, list stacking, and pagination visibility. Consumed by the cash screens (Cash Shifts, Cash Reconciliation), sales history, and the dashboard stock-alerts and recent-movements widgets, so each page does not restate the styling boilerplate (mirrors `spec-shared-pager-navigation-102`).

*Extracted 2026-09-16 from the verbatim styling and pagination requirements previously duplicated across `cash-screens-mobile-027`, `dashboard-recent-movements-mobile-045`, `dashboard-stock-alerts-mobile-046`, and `sales-history-mobile-093`; page-specific card content and actions remain owned by the consuming page specs.*

## Synopsis

Each consuming screen renders its data twice behind breakpoint classes: a table visible only at 1024 px viewport width and above (`hidden lg:block`) and a vertical card list visible only below it (`lg:hidden`), so exactly one of the two layouts is ever in the DOM per viewport. Cards are rounded-xl bordered containers (`surface-container-lowest` background, `p-4` padding) stacked with a 0.75rem (`gap-3`) gap. The pagination footer sits outside both layouts and stays visible and functional whichever view is active.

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

### Requirement: Table and card list are mutually exclusive per viewport
The table layout and the card list SHALL be gated on opposite sides of the 1024 px breakpoint (`hidden lg:block` for the table, `lg:hidden` for the card list), so exactly one of the two layouts is rendered for a given viewport and neither duplicates the other's content.

#### Scenario: Only one layout renders
- **WHEN** a consuming screen renders at any viewport width
- **THEN** either the table (at 1024 px and above) or the card list (below 1024 px) is rendered, never both

### Verification checklist

- [ ] Mobile card list uses vertical stacking — scenarios below stay green
- [ ] Card has rounded border container — scenarios below stay green
- [ ] Pagination is visible for both table and card list — scenarios below stay green
- [ ] Table and card list are mutually exclusive per viewport — scenarios below stay green
