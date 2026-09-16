---
spec_id: product-search-084
title: Product Search
status: implemented
created: 2026-09-16
---

# Spec: Product Search (product-search-084)

## Purpose

The POS sale flow starts with finding a product in a single interaction — by name fragment or barcode scan — while a customer waits. This capability defines that search: case-insensitive matching accelerated by a PostgreSQL trigram index, prefix matches ranked first, category filtering, and a result row that shows stock and the price with its selling unit so a cashier can pick the right item in one glance. Keyboard navigation keeps the flow hands-on-keyboard.

_Migrated from `openspec/specs/product-search/spec.md` (2026-09-16)._

## Synopsis

Product search SHALL match product name and barcode case-insensitively as a substring (`ILIKE '%term%'` on name or barcode), rank products whose name starts with the term above substring-only matches, and use the `pg_trgm` GIN index on `Products.Name` to accelerate the pattern. Search SHALL accept a category filter that restricts results to that category, and no filter SHALL mean all categories. Each result row SHALL show stock formatted per `stock-quantity-formatting-107` and a single price tag combining price and selling unit formatted per `money-formatting-064`; no standalone price label SHALL appear elsewhere on the row. Users SHALL move through results with ↑/↓ and select with Enter.

## Acceptance criteria

### Requirement: Case-insensitive search with prefix prioritization
The backend search SHALL support case-insensitive substring matching on product name and barcode, with exact prefix matches prioritized in results. The `pg_trgm` GIN index accelerates this pattern in PostgreSQL.

#### Scenario: Case-insensitive search
- **WHEN** a user searches "LECHE"
- **THEN** the system SHALL return products matching "leche" case-insensitively

#### Scenario: Prefix match is prioritized
- **WHEN** a search term matches the start of a product name
- **THEN** that product SHALL appear first in results, before substring-only matches
- **AND** within the same rank tier results SHALL be ordered by name

#### Scenario: Search with no term returns the full list ordered by name
- **WHEN** a product search is made without a search term
- **THEN** results SHALL be all (active) products ordered by name
- **AND** no trigram pattern matching SHALL be applied

#### Scenario: Barcode-only match still ranks by name prefix
- **WHEN** a search term matches only a product's barcode and not its name
- **THEN** the product SHALL be returned in the substring tier
- **AND** a product matching neither name nor barcode SHALL fail to appear in results

### Requirement: Filter by category in product search
The product search SHALL allow filtering by category via a dropdown selector.

#### Scenario: Filter products by category
- **WHEN** a user selects a category filter and types a search term
- **THEN** the system SHALL call `ProductService.GetProductsAsync(search, categoryId)` with the selected category

#### Scenario: No category filter shows all
- **WHEN** no category is selected
- **THEN** the system SHALL search across all categories

### Requirement: Show stock in search results
Each product result SHALL display current stock level alongside name and price.

#### Scenario: Stock visible in results
- **WHEN** search results are displayed
- **THEN** each result SHALL show `ProductDto.Stock` formatted as "Stock: N" with the number formatted per `stock-quantity-formatting-107`

#### Scenario: Low stock indicator
- **WHEN** product stock ≤ MinStock
- **THEN** the stock label SHALL use a warning color (text-secondary)

### Requirement: Show price with selling unit in results
Each product result SHALL display its price combined with the selling unit in a single tag on the right, formatted as `$X.XX / Unidad` for unit products and `$X.XX / KG` for weight products. A standalone price label SHALL NOT appear elsewhere on the result row.

#### Scenario: Unit product shows price with Unidad tag
- **WHEN** search results include a product whose `UnitType` is "Unit" with price $1.99
- **THEN** the result SHALL show a tag reading "$1.99 / Unidad"

#### Scenario: Weight product shows price with KG tag
- **WHEN** search results include a product whose `UnitType` is "Weight" with price $3.50
- **THEN** the result SHALL show a tag "$3.50 / KG"

#### Scenario: No separate price label on the row
- **WHEN** a search result is displayed
- **THEN** the price SHALL appear only inside the selling-unit tag, and SHALL NOT be duplicated on the left side of the result row

### Requirement: Keyboard navigation in search results
Users SHALL navigate search results using ↑↓ arrow keys and select with Enter.

#### Scenario: Arrow down highlights next result
- **WHEN** the search input has focus and user presses ↓
- **THEN** the first (or next) result SHALL be highlighted

#### Scenario: Arrow up highlights previous result
- **WHEN** a result is highlighted and user presses ↑
- **THEN** the previous result SHALL be highlighted (or return to input if at top)

#### Scenario: Enter selects highlighted result
- **WHEN** a result is highlighted and user presses Enter
- **THEN** the product SHALL be selected (same as clicking)

### Verification checklist

- [ ] Case-insensitive search with prefix prioritization — scenarios below stay green
- [ ] Filter by category in product search — scenarios below stay green
- [ ] Show stock in search results — scenarios below stay green
- [ ] Show price with selling unit in results — scenarios below stay green
- [ ] Keyboard navigation in search results — scenarios below stay green
