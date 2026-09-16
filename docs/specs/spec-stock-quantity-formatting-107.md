---
spec_id: stock-quantity-formatting-107
title: Stock Quantity Formatting
status: implemented
created: 2026-09-16
---

# Spec: Stock Quantity Formatting (stock-quantity-formatting-107)

## Purpose

Quantities are stored with up to three decimals (weight sells in fractions of a kilogram), but a cashier should never see `85.000` on a unit item or a weight rounded to `15.7` when the scale said `15.67` — a rounding failure at display or entry time hides real stock discrepancies. This capability defines one formatting rule per unit type — whole numbers for unit items, stored precision up to three decimals with `kg` suffix and trailing zeros trimmed for weight items — applied consistently to display, input, and receipts.

_Migrated from `openspec/specs/stock-quantity-formatting/spec.md` (2026-09-16)._

## Synopsis

Unit items (`UnitType == "Unit"`) SHALL render stock and quantity as a whole number rounded to the nearest integer, with no decimals, separators, or trailing zeros, everywhere they are shown (POS search, inventory, cart, receipts). Weight items (`UnitType == "Weight"`) SHALL render with their stored precision up to three decimal places, trailing zeros trimmed, and the `kg` suffix — never rounded to fewer decimals than stored. Every stock editor entry point SHALL show the trimmed stored value, accept whole numbers for unit items and up to three decimals for weight items, and preserve weight decimals on save; the Inventory table SHALL NOT offer inline stock inputs. Quantities rendered without the unit-type-aware helper SHALL still trim trailing zeros while preserving up to three decimals.

## Acceptance criteria

### Requirement: Unit stock renders as a whole number
Stock and quantity for unit items (`UnitType == "Unit"`) SHALL be displayed as a whole number without thousands separators, decimals or trailing zeros.

#### Scenario: Displaying unit stock of 85
- **WHEN** a unit item has stock 85 and is shown in POS search, inventory, cart or a receipt
- **THEN** the quantity displays as `85`
- **AND** the display contains no `.000` or thousands separator

#### Scenario: Displaying a unit item with a fractional stock value
- **WHEN** a unit item's stored stock has a fractional part (e.g. 10.5)
- **THEN** the quantity displays rounded to the nearest whole number (e.g. `11`)

#### Scenario: Displaying unit quantity in the cart
- **WHEN** a unit item with quantity 2 is in the cart
- **THEN** the cart and receipt display `2` with no decimals or separators

### Requirement: Weight stock renders with stored precision and unit
Stock and quantity for weight items (`UnitType == "Weight"`) SHALL be displayed with the stored precision up to three decimal places and the unit suffix `kg`, without thousands separators and without trailing zeros.

#### Scenario: Displaying weight stock of 15.6
- **WHEN** a weight item has stock 15.6
- **THEN** the quantity displays as `15.6 kg`

#### Scenario: Displaying weight stock with trailing zeros removed
- **WHEN** a weight item has stock 15.0
- **THEN** the quantity displays as `15 kg` (no unnecessary `.0`)

#### Scenario: Displaying a weight quantity in the cart
- **WHEN** a weight item with weight 0.5 is in the cart
- **THEN** the cart and receipt display `0.5 kg`

### Requirement: Weight stock is not rounded for display
Weight stock SHALL be displayed with its stored precision (up to three decimal places) and SHALL NOT be rounded to a single decimal.

#### Scenario: Displaying a multi-decimal weight stock
- **WHEN** a weight item's stored stock is 15.67
- **THEN** the quantity displays as `15.67 kg`

#### Scenario: Displaying a three-decimal weight stock
- **WHEN** a weight item's stored stock is 15.350
- **THEN** the quantity displays as `15.35 kg`

### Requirement: Stock input precision follows unit type
Every stock editor entry point (the Editar Stock modal, the Stock field in the Edit Product modal, and the restock deep-link flow) SHALL show the stored stock value with trailing zeros trimmed, accept whole numbers for unit items and up to three decimal places for weight items, and preserve weight decimals on save. The Inventory table SHALL NOT offer inline stock inputs; tapping the stock value opens the Editar Stock modal.

#### Scenario: Editing unit stock
- **WHEN** a cashier edits stock for a unit item whose stored stock is 85.000
- **THEN** the input shows `85` (no trailing zeros)
- **AND** the input accepts whole numbers only
- **AND** fractional input (e.g. 10.5) is rounded to a whole number on save

#### Scenario: Editing weight stock
- **WHEN** a cashier edits stock for a weight item whose stored stock is 15.350
- **THEN** the input shows `15.35` (no trailing zeros)
- **AND** the input accepts up to three decimal places (e.g. 15.35)
- **AND** the saved value preserves the entered decimals (e.g. 15.35 is not rounded to 15.4)

#### Scenario: Tapping stock in the inventory table
- **WHEN** a manager taps a product's stock value in the Inventory table
- **THEN** no inline input appears in the cell
- **AND** the Editar Stock modal opens with the trimmed stored value selected

### Requirement: Receipt quantities follow unit-type precision
Receipt line quantities SHALL be formatted with no decimals for unit items and with the stored precision up to three decimal places for weight items.

#### Scenario: Printing a receipt with a weight line
- **WHEN** a receipt is generated for a sale containing a weight item of 15.65 kg
- **THEN** the receipt line displays `15.65 kg`

#### Scenario: Printing a receipt with a unit line
- **WHEN** a receipt is generated for a sale containing a unit item of quantity 3
- **THEN** the receipt line displays `3` with no decimals or separators

### Requirement: Raw quantity displays trim trailing zeros
Quantity and stock values rendered without the unit-type-aware helper (dashboard recent movements, sales history details, order details, pending orders sidebar, store search) SHALL display with trailing zeros trimmed while preserving up to three decimals.

#### Scenario: Displaying a stock movement of 85.000
- **WHEN** a recent stock movement has quantity 85.000
- **THEN** the dashboard shows `+85`

#### Scenario: Displaying a fractional sale line
- **WHEN** a sale line has quantity 0.500
- **THEN** the sales history shows `0.5`

#### Scenario: Displaying store search stock of 85.000
- **WHEN** a store search result has stock 85.000
- **THEN** the store search shows `Stock: 85`

### Verification checklist

- [ ] Unit stock renders as a whole number — scenarios below stay green
- [ ] Weight stock renders with stored precision and unit — scenarios below stay green
- [ ] Weight stock is not rounded for display — scenarios below stay green
- [ ] Stock input precision follows unit type — scenarios below stay green
- [ ] Receipt quantities follow unit-type precision — scenarios below stay green
- [ ] Raw quantity displays trim trailing zeros — scenarios below stay green
