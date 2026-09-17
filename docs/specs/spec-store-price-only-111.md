---
spec_id: store-price-only-111
title: Store Price Only
status: implemented
created: 2026-09-16
---

# Spec: Store Price Only (store-price-only-111)

## Purpose

The same product can cost different amounts in different stores. Modeling price on the product itself forces a single global price and invites per-store override hacks. This capability makes the store's price (`StoreProductPrice`) the single source of truth: there is no global catalog price, sales always charge the store's price, and selling without a configured price is an explicit validation error instead of a silent zero.

_Migrated from `openspec/specs/store-price-only/spec.md` (2026-09-16)._

_Unscoped price resolution contract (`IStoreProductPriceResolver.GetPriceAsync`/`GetPricesAsync` with no `storeId`): such requests are NOT a supported surface — the resolver returns `0` for every product without consulting the database, and no HTTP route exposes them. If multiple price rows ever match a product, the value of an arbitrary row is used (no max/min/base-price rule; the unique `(StoreId, ProductId)` index currently guarantees one row per store and product). Real marketplace-without-store semantics (max/min/base price) SHALL be defined before any store-less surface is exposed (task-define-price-resolver-semantics-for-unscoped-requests)._

## Synopsis

The `Product` entity SHALL have no price; every price SHALL live on a `StoreProductPrice` row (store + product) and no DTO, service, or repository SHALL reference a product-level price or fall back to one. The sale flow SHALL charge the caller's store price for every item and SHALL reject with `400 Bad Request` any item whose store price is missing, zero, or negative, without persisting the sale. Creating a product SHALL create the caller's `StoreProductPrice` from the request; updating a product SHALL update the caller's store price and record a price-history entry when it changed. Selecting products for a store SHALL initialize the store price to zero. Storefront and marketplace listings SHALL exclude products without a positive price for the store being shown.

## Acceptance criteria

### Requirement: Product has no global price

The `Product` entity SHALL have no price. All prices SHALL live on `StoreProductPrice` (store + product). No DTO, service, or repository SHALL reference a product-level price.

#### Scenario: Product entity has no price property

- **WHEN** a `Product` is created
- **THEN** it SHALL have no `Price` field
- **AND** no `Price` column SHALL exist on the products table

#### Scenario: No catalog-price fallback exists

- **WHEN** any service resolves a product price for a store
- **THEN** it SHALL use only the store's `StoreProductPrice`
- **AND** there SHALL be no fallback to a product-level price

### Requirement: Sales charge the store's price

The sale flow SHALL charge the caller's store price for every item, and SHALL reject items without a configured store price.

#### Scenario: Sale uses the store price

- **WHEN** a sale is created with items priced in the caller's store
- **THEN** each line item SHALL be charged at the store's `StoreProductPrice`

#### Scenario: Sale without store price is rejected

- **WHEN** a sale item has no `StoreProductPrice` row for the caller's store, or its price is zero or negative
- **THEN** the sale SHALL fail with a `400 Bad Request` validation error naming the product without a price
- **AND** no sale SHALL be persisted

### Requirement: Creating and updating a product sets the caller's store price

Creating a product SHALL set the caller's store price from the request; updating a product SHALL update the caller's store price.

#### Scenario: Create product sets store price

- **WHEN** a Manager creates a product with a price
- **THEN** the product SHALL be created without a global price
- **AND** a `StoreProductPrice` row SHALL be created for the caller's store with the requested price

#### Scenario: Create product with non-positive price is rejected

- **WHEN** a Manager submits a product creation with a price of zero or less
- **THEN** the request SHALL fail with a `400 Bad Request` validation error
- **AND** no product or store price row SHALL be created

#### Scenario: Update product updates store price

- **WHEN** a Manager updates a product with a new price
- **THEN** the caller's store `StoreProductPrice` SHALL be updated to the new price
- **AND** a price history entry SHALL be recorded when the price changed

#### Scenario: Update with unchanged price records no history

- **WHEN** a Manager updates a product keeping the same store price
- **THEN** the store price row is rewritten with the same value
- **AND** no new price history entry SHALL be created

### Requirement: Selected products are priced by the store

Selecting products for a store SHALL NOT invent a price; the store sets prices afterwards in the inventory screen.

#### Scenario: Selection initializes price to zero

- **WHEN** a Manager selects products for a store
- **THEN** each selected product SHALL get a `StoreProductPrice` row with price zero
- **AND** the sale flow SHALL reject those products until a price is set

### Requirement: Public surfaces exclude unpriced products

Storefront and marketplace results SHALL exclude products that have no configured price for the store being shown.

#### Scenario: Unpriced product excluded from storefront

- **WHEN** a storefront listing is requested for a store
- **THEN** products without a positive `StoreProductPrice` for that store SHALL NOT appear (the storefront catalog query filters on `StoreProductPrices.Price > 0` for the store)

#### Scenario: Unpriced product excluded from marketplace

- **WHEN** a marketplace search matches a product without a positive store price
- **THEN** that product SHALL NOT appear with a price of zero (the marketplace query requires stock > 0 and price > 0 for the listing store)

### Verification checklist

- [ ] Product has no global price — scenarios below stay green
- [ ] Sales charge the store's price — scenarios below stay green
- [ ] Creating and updating a product sets the caller's store price — scenarios below stay green
- [ ] Selected products are priced by the store — scenarios below stay green
- [ ] Public surfaces exclude unpriced products — scenarios below stay green
