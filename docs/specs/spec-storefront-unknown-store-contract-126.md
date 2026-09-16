---
spec_id: storefront-unknown-store-contract-126
title: Storefront Unknown Store Contract
status: implemented
created: 2026-09-16
---

# Spec: Storefront Unknown Store Contract (storefront-unknown-store-contract-126)

## Purpose

Every anonymous storefront read resolves the store from the caller-supplied `subdomain` parameter. Before this contract, an unknown or inactive store and an empty catalog were indistinguishable — both returned `200 OK` with nothing in them, so a shopper with a mistyped link saw a silently empty shop. This capability fixes one uniform resolution contract for all storefront reads so clients can distinguish "store unavailable" from "store with no products", and the storefront renders an explicit not-found state.

_This spec owns the unknown-store/inactive-store/missing-subdomain semantics for all anonymous store-scoped reads; other specs reference it instead of restating them._

_Migrated from `openspec/specs/storefront-unknown-store-contract/spec.md` (2026-09-16)._

## Synopsis

Every anonymous store-scoped storefront endpoint (products list, product detail, categories, cart read/upsert/delete, order creation) SHALL resolve the store from the `subdomain` query parameter through one shared resolution path and apply one uniform contract: a `400 Bad Request` client error when the subdomain is missing or whitespace, `404 Not Found` when the store does not exist or is inactive (resolution lower-cases and trims the subdomain), and `200 OK`/`201 Created` only when the store exists and is active. An unknown or inactive store SHALL NOT be reported as an empty catalog or an empty cart. The storefront page SHALL render the "Tienda no encontrada" empty state when the catalog requests return 404, instead of an empty product grid.

## Acceptance criteria

### Requirement: Uniform store resolution contract on anonymous storefront reads
Every anonymous store-scoped storefront endpoint (products list, product detail, categories) SHALL resolve the store from the `subdomain` query parameter and apply one uniform contract: `404 Not Found` when the store does not exist or is inactive, `400 Bad Request` when the subdomain is missing, and `200 OK` only when the store exists and is active. An unknown or inactive store SHALL NOT be reported as an empty catalog.

#### Scenario: Products list for unknown store
- **WHEN** an anonymous request calls `GET /api/storefront/products` with a subdomain that does not match any store
- **THEN** the response SHALL be `404 Not Found`
- **AND** the response SHALL NOT be an empty product page

#### Scenario: Products list for inactive store
- **WHEN** an anonymous request calls `GET /api/storefront/products` with the subdomain of an inactive store
- **THEN** the response SHALL be `404 Not Found`

#### Scenario: Products list without subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/products` without a subdomain (or with whitespace only)
- **THEN** the response SHALL be `400 Bad Request`

#### Scenario: Categories for unknown or inactive store
- **WHEN** an anonymous request calls `GET /api/storefront/categories` with the subdomain of a store that does not exist or is inactive
- **THEN** the response SHALL be `404 Not Found`

#### Scenario: Categories without subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/categories` without a subdomain
- **THEN** the response SHALL be `400 Bad Request`

#### Scenario: Cart reads apply the same contract
- **WHEN** an anonymous request calls `GET`/`POST`/`DELETE` on `/api/storefront/carts` with an unknown, inactive, or missing subdomain
- **THEN** the same `404`/`400` contract SHALL apply before any cart state is touched

#### Scenario: Subdomain matching is case-insensitive
- **WHEN** an anonymous request carries a subdomain that differs only in case or surrounding whitespace from the stored value
- **THEN** the request SHALL resolve to the store (the subdomain is trimmed and lower-cased before lookup)

#### Scenario: Valid store with empty catalog
- **WHEN** an anonymous request calls `GET /api/storefront/products` with the subdomain of an active store that has no visible products
- **THEN** the response SHALL be `200 OK` with an empty product page

### Requirement: Storefront shows a not-found state for unknown stores
The storefront page SHALL show a "store not found" empty state when the store-scoped catalog requests return 404, instead of rendering an empty product grid that reads as a store without products.

#### Scenario: Shopper opens an unknown storefront URL
- **WHEN** the storefront page receives a 404 from the products or categories request
- **THEN** the page SHALL render the "Tienda no encontrada" empty state
- **AND** the page SHALL NOT render an empty product grid as if the store simply had no products

#### Scenario: Valid store renders normally
- **WHEN** the storefront page loads for an active store
- **THEN** the page SHALL render the catalog and category chips as usual

### Verification checklist

- [ ] Uniform store resolution contract on anonymous storefront reads — scenarios below stay green
- [ ] Storefront shows a not-found state for unknown stores — scenarios below stay green
