---
spec_id: inventory-alerts-table-055
title: Inventory Alerts Table
status: implemented
created: 2026-09-16
---

# Spec: Inventory Alerts Table (inventory-alerts-table-055)

## Purpose

Unified table widget on the inventory dashboard (Dashboard.razor, `/inventory`) that consolidates out-of-stock and low-stock alerts in a single view, grouped by alert type with per-group counters in the group headers. Invariant: the group a row belongs to identifies its alert type, so no per-row status badge exists. Scope covers the alerts widget, the reduced stat-card header, and the API alert limit; the mobile card rendering of the same widget is owned by `dashboard-stock-alerts-mobile-046`, and the deep link target is owned by `restock-deep-link-091`.

## Synopsis

The dashboard SHALL render critical stock alerts as one unified widget, split into a "Sin Stock" group (items with `CurrentStock == 0`) followed by a "Stock Bajo" group (items with `CurrentStock > 0`), each group rendered only when non-empty and headed by its type label and item count. Each row SHALL show the product name, barcode, category, and a `current / minimum` stock ratio badge with a "Reabastecer" deep link per `restock-deep-link-091`; no per-row "Estado" badge SHALL be rendered. When there are no alerts, the widget SHALL be replaced by a single success message. The dashboard stat header SHALL show exactly three cards (Total SKU, Valor del Inventario, Rotación). The dashboard stats API SHALL return at most 10 critical stock alerts. If loading the stats fails, the failure SHALL be logged as a warning and the page SHALL remain on its loading state instead of rendering partial data.

## Acceptance criteria

### Requirement: Unified stock alerts table
The system SHALL display stock alerts on the dashboard grouped by alert type ("Sin Stock" and "Stock Bajo"). Each group SHALL only render if it contains at least one item. When no alerts exist, the entire section (header and table) SHALL be replaced by a single message: "No hay alertas de Stock. Todos los artículos están propiamente abastecidos."

#### Scenario: No alerts show success message
- **WHEN** the dashboard loads with an empty `CriticalStockAlerts` list
- **THEN** the "Alertas Críticas de Stock" section header SHALL NOT render
- **AND** only the message "No hay alertas de Stock. Todos los artículos están propiamente abastecidos." SHALL be visible

#### Scenario: Only Sin Stock alerts present
- **WHEN** the dashboard loads with alerts where all items have `CurrentStock == 0`
- **THEN** the "Sin Stock" group SHALL render with its count
- **AND** the "Stock Bajo" group SHALL NOT render

#### Scenario: Only Stock Bajo alerts present
- **WHEN** the dashboard loads with alerts where all items have `CurrentStock > 0`
- **THEN** the "Stock Bajo" group SHALL render with its count
- **AND** the "Sin Stock" group SHALL NOT render

#### Scenario: Both alert types present
- **WHEN** the dashboard loads with alerts containing both `CurrentStock == 0` and `CurrentStock > 0` items
- **THEN** the "Sin Stock" group SHALL render before the "Stock Bajo" group
- **AND** each group header SHALL display its type label and item count

#### Scenario: Sin Stock items appear before Stock Bajo items
- **WHEN** the table contains items with `CurrentStock = 0` and items with `CurrentStock > 0`
- **THEN** all items with `CurrentStock = 0` SHALL appear in the "Sin Stock" group before items with `CurrentStock > 0` in the "Stock Bajo" group

### Requirement: Removed Estado badge column
The table SHALL NOT include an "Estado" column. The group sub-header already identifies the alert type for all items within that group.

#### Scenario: Estado column is absent
- **WHEN** the alerts table renders on desktop
- **THEN** there is no "Estado" column header or per-row status badge

### Requirement: Stat card grid reduction
The dashboard stat card grid SHALL reduce from 5 columns to 3 columns when the low-stock and out-of-stock cards are removed.

#### Scenario: Three stat cards displayed
- **WHEN** the dashboard renders the stat card grid
- **THEN** only "Total SKU", "Valor del Inventario", and "Rotación" cards SHALL be displayed

### Requirement: Increased alert limit
The API SHALL return up to 10 critical stock alerts (increased from 5) to accommodate the merged view.

#### Scenario: API returns up to 10 items
- **WHEN** the dashboard API endpoint is called
- **THEN** the response SHALL contain up to 10 critical stock alerts

### Requirement: Stats load failure keeps the dashboard in its loading state
If the dashboard stats request fails, the dashboard SHALL log the exception at warning level and SHALL NOT render stat cards, alerts, or movements from stale or partial data.

#### Scenario: Stats request fails
- **WHEN** `DashboardService.GetStatsAsync` throws (network or API error)
- **THEN** the exception is logged as a warning
- **AND** the page continues to render its loading spinner because `stats` remains null

### Verification checklist

- [ ] Unified stock alerts table — scenarios below stay green
- [ ] Removed Estado badge column — scenarios below stay green
- [ ] Stat card grid reduction — scenarios below stay green
- [ ] Increased alert limit — scenarios below stay green
- [ ] Stats load failure keeps the dashboard in its loading state — scenarios below stay green

