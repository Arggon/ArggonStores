---
spec_id: money-formatting-064
title: Money Formatting
status: implemented
created: 2026-09-16
---

# Spec: Money Formatting (money-formatting-064)

## Purpose

Money rendered by whatever the device locale dictates produces inconsistent amounts (`1.234,50` on one device, `1,234.50` on another) for the same figure — unacceptable on receipts, totals, and payment confirmations. This capability pins one canonical money format for every surface, lets the storefront honor a store-configured currency symbol, and standardizes cart line summaries and unit labels so the same amount reads identically everywhere.

_Owner of UI money rendering. The receipt (printed ticket) rendering is owned by `api-money-formatting-005`; stock/quantity formatting is owned by `stock-quantity-formatting-107`._

_Migrated from `openspec/specs/money-formatting/spec.md` (2026-09-16)._

## Synopsis

Every money amount shown across POS, storefront, and admin surfaces SHALL render as a currency symbol immediately followed by a grouped number with exactly two decimals (invariant culture: `N2` — comma thousands separator, period decimal), identically regardless of device or browser locale. Storefront surfaces SHALL use the symbol delivered by the server through `PublicStoreDto.CurrencySymbol`, falling back to `$` when it is missing or empty; POS and admin surfaces SHALL render `$`. Cart line summaries SHALL follow the item unit type — weight items as `0.5 kg × $20.00/kg`, unit items as `×3 @ $10.00` — with identical text on every cart surface. Price-per-unit labels SHALL be `kg` for weight, `lt` for volume, and `und` for any other unit type.

## Acceptance criteria

### Requirement: Money amounts render in a single canonical format
All money amounts shown across POS, storefront, and admin surfaces (cart totals, checkout, payment, orders, sales history, dashboard, pending orders, inventory, order confirmation) SHALL render as a currency symbol immediately followed by a grouped number with exactly two decimals, and SHALL render identically on every surface regardless of the device or browser locale configuration. Storefront surfaces SHALL use the currency symbol provided by the server through the public store payload (`PublicStoreDto.CurrencySymbol`), and SHALL fall back to `$` when that value is missing or empty. POS and admin surfaces SHALL continue to render the `$` symbol.

#### Scenario: Same amount renders identically on different surfaces
- **WHEN** an order with total 1234.5 is displayed in the POS cart, the checkout panel, the payment modal, the Orders page, and the Sales History page
- **THEN** every surface renders the identical string `$1,234.50`

#### Scenario: Rendering is independent of device locale
- **WHEN** the app runs on a device whose browser locale formats decimals with a comma (e.g. `es-AR`) and on one that uses a period (e.g. `en-US`)
- **THEN** the same amount renders with the same grouping and decimals on both devices (symbol and number are locale-independent)

#### Scenario: Large amounts include thousands separators
- **WHEN** the dashboard shows an inventory value of 12345.67
- **THEN** it renders as `$12,345.67` with a thousands separator

#### Scenario: Zero amount
- **WHEN** a money amount is 0
- **THEN** it renders as `<symbol>0.00` (e.g. `$0.00` on POS surfaces)

#### Scenario: Storefront uses the store-configured currency symbol
- **WHEN** the public store payload for a storefront reports `currencySymbol` as `₡`
- **THEN** every money amount shown on that storefront (catalog cards, cart, checkout totals, order confirmation) renders with `₡` followed by the canonical number format (e.g. `₡1,234.50`)

#### Scenario: Storefront falls back to the default symbol
- **WHEN** the public store payload omits `currencySymbol` or reports an empty value
- **THEN** storefront money amounts render with the default `$` symbol without a formatting error

#### Scenario: Symbol change is reflected without number-format change
- **WHEN** the store's configured currency symbol changes
- **THEN** storefront amounts render with the new symbol while keeping the grouped two-decimal number format unchanged

### Requirement: Cart line summary follows the item unit type
The cart line summary SHALL display weight items as the quantity with unit suffix, the unit price per kilogram, and money in the canonical money format (e.g. `0.5 kg × $20.00/kg`), and unit items as a quantity marker followed by price (e.g. `×3 @ $10.00`). The summary text SHALL be identical wherever the cart is rendered (POS cart panel and cart items grid).

#### Scenario: Weight item summary
- **WHEN** a cart line holds a weight item of 0.5 kg priced at $20.00 per kg
- **THEN** the summary reads `0.5 kg × $20.00/kg`

#### Scenario: Unit item summary
- **WHEN** a cart line holds a unit item with quantity 3 priced at $10.00
- **THEN** the summary reads `×3 @ $10.00`

#### Scenario: Same summary in both cart surfaces
- **WHEN** the same cart is rendered in the POS cart panel and in the cart items grid
- **THEN** both surfaces render the identical summary text for each line

### Requirement: Product unit labels are canonical
Price-per-unit labels for products SHALL be `kg` for weight products, `lt` for volume products, and `und` for any other unit type, in every surface that shows a price per unit (storefront catalog cards and storefront pages).

#### Scenario: Weight product label
- **WHEN** a weight product priced at 15.5 is shown in the storefront catalog
- **THEN** the price renders as `$15.50/kg`

#### Scenario: Volume product label
- **WHEN** a volume product priced at 8 is shown in the storefront
- **THEN** the price renders as `$8.00/lt`

#### Scenario: Unit product label
- **WHEN** a unit product priced at 4.9 is shown in the storefront
- **THEN** the price renders as `$4.90/und`

### Verification checklist

- [ ] Money amounts render in a single canonical format — scenarios below stay green
- [ ] Cart line summary follows the item unit type — scenarios below stay green
- [ ] Product unit labels are canonical — scenarios below stay green
