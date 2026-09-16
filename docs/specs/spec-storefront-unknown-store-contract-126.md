---
spec_id: storefront-unknown-store-contract-126
title: Storefront Unknown Store Contract
status: implemented
created: 2026-09-16
---

# Spec: Storefront Unknown Store Contract (storefront-unknown-store-contract-126)

## Purpose

# Storefront Unknown Store Contract Specification

One uniform HTTP contract for the anonymous, store-scoped storefront reads: every endpoint resolves the store from the subdomain the same way, so clients can distinguish an unavailable store from an empty catalog, and shoppers see an explicit not-found state instead of a silently empty storefront.

## Design

Migrated verbatim from `openspec/specs/storefront-unknown-store-contract/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-unknown-store-contract` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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
- **WHEN** an anonymous request calls `GET /api/storefront/products` without a subdomain
- **THEN** the response SHALL be `400 Bad Request`

#### Scenario: Categories for unknown or inactive store
- **WHEN** an anonymous request calls `GET /api/storefront/categories` with the subdomain of a store that does not exist or is inactive
- **THEN** the response SHALL be `404 Not Found`

#### Scenario: Categories without subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/categories` without a subdomain
- **THEN** the response SHALL be `400 Bad Request`

#### Scenario: Valid store with empty catalog
- **WHEN** an anonymous request calls `GET /api/storefront/products` with the subdomain of an active store that has no visible products
- **THEN** the response SHALL be `200 OK` with an empty product page

### Requirement: Storefront shows a not-found state for unknown stores
The storefront page SHALL show a "store not found" empty state when the store-scoped catalog requests return 404, instead of rendering an empty product grid that reads as a store without products.

#### Scenario: Shopper opens an unknown storefront URL
- **WHEN** the storefront page receives a 404 from the products or categories request
- **THEN** the page SHALL render the not-found empty state
- **AND** the page SHALL NOT render an empty product grid as if the store simply had no products

#### Scenario: Valid store renders normally
- **WHEN** the storefront page loads for an active store
- **THEN** the page SHALL render the catalog and category chips as usual

### Verification checklist

- [ ] Uniform store resolution contract on anonymous storefront reads — scenarios below stay green
- [ ] Storefront shows a not-found state for unknown stores — scenarios below stay green

