---
spec_id: restock-deep-link-091
title: Restock Deep Link
status: implemented
created: 2026-09-16
---

# Spec: Restock Deep Link (restock-deep-link-091)

## Purpose

Close the loop between a critical stock alert on the manager dashboard and the restock action: one tap on "Reabastecer" must land the manager inside the inventory screen's stock-edit flow for the exact product that raised the alert, with no re-searching. This spec owns the deep link handoff; the inventory screen itself and the stock update it performs are separate capabilities.

## Synopsis

The dashboard's "Reabastecer" action navigates to `/inventory/products?productId={id}` carrying the alerting product's identifier, without changing the destination screen. On load with a `productId` query parameter, the inventory screen opens the "Editar Stock" modal for that product, prefilled with its current store stock. If the product is not in the current page of results, the screen first prefills the search box with the product's barcode (or name when it has none), reloads from the first page, then opens the modal. When the product cannot be located at all, no modal opens and the inventory screen stays fully usable.

## Acceptance criteria

### Requirement: Dashboard alert restock action carries product context
The "Reabastecer" action on a critical stock alert in the manager dashboard SHALL navigate to the inventory screen passing the identifier of the product that triggered the alert, so the inventory screen can resume the restock flow for that specific item.

#### Scenario: Manager clicks Reabastecer on an alert
- **WHEN** a manager clicks "Reabastecer" on a critical stock alert row
- **THEN** the browser navigates to `/inventory/products?productId={id}`
- **AND** `{id}` is the `ProductId` of the alert's product

#### Scenario: Navigation target is unchanged
- **WHEN** a manager clicks "Reabastecer" on an alert row
- **THEN** the destination is the existing inventory screen (`/inventory/products`)
- **AND** only the query string carries the additional product context

### Requirement: Inventory auto-opens stock edit for the targeted product
When the inventory screen loads with a `productId` query parameter, it SHALL automatically open the stock edit flow ("Editar Stock" modal) for that product, prefilled with the product's current store stock, so the manager can restock without re-searching.

#### Scenario: Target product visible in the current list
- **WHEN** the inventory screen loads with `productId` and the product is present in the current results
- **THEN** the "Editar Stock" modal SHALL open for that product without any search action
- **AND** the modal SHALL show the product's current store stock

#### Scenario: No productId parameter
- **WHEN** the inventory screen loads without a `productId` query parameter
- **THEN** the stock edit modal SHALL NOT auto-open
- **AND** the inventory screen SHALL behave as it does today

### Requirement: Target product located when not in the current view
When the targeted product is not in the currently loaded inventory results (for example due to pagination or a category filter), the inventory screen SHALL locate it before opening the stock edit flow.

#### Scenario: Target product on a later page
- **WHEN** the inventory screen loads with `productId` and the product is not in the current page of results
- **THEN** the search box SHALL be prefilled with the product's barcode
- **AND** the results SHALL be reloaded from the first page
- **AND** the "Editar Stock" modal SHALL open for the product with its current store stock

#### Scenario: Target product has no barcode
- **WHEN** the targeted product has no barcode and is not in the current results
- **THEN** the search box SHALL be prefilled with the product's name instead
- **AND** the "Editar Stock" modal SHALL open for the product

#### Scenario: Target product cannot be found
- **WHEN** the targeted product cannot be located in the inventory (the product lookup fails or the product no longer exists)
- **THEN** no stock edit modal SHALL open
- **AND** the inventory screen SHALL remain fully usable without error

### Verification checklist

- [ ] Dashboard alert restock action carries product context — scenarios below stay green
- [ ] Inventory auto-opens stock edit for the targeted product — scenarios below stay green
- [ ] Target product located when not in the current view — scenarios below stay green

