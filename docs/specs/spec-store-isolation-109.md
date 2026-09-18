---
spec_id: store-isolation-109
title: Store Isolation
status: implemented
created: 2026-09-16
---

# Spec: Store Isolation (store-isolation-109)

## Purpose

The API is multi-tenant: many stores share one deployment, one product catalog, and one database. Any leak across tenant boundaries — reading another store's sales, writing another store's inventory — is a data breach. This capability guarantees that authenticated POS and management endpoints can only read and write data belonging to the caller's store, with the store resolved from the access token (`StoreId` claim) through a single shared helper and enforced by one shared request filter.

_Migrated from `openspec/specs/store-isolation/spec.md` (2026-09-16)._

## Synopsis

The caller's store id SHALL be resolved from the `StoreId` claim of the access token by a single `ClaimsPrincipal` extension (`GetStoreId`), without a database query; the same extension provides `GetUserId`. Protected multi-tenant endpoints (POS products, sales, dashboard, stores) SHALL reject authenticated users without a `StoreId` claim with `403 Forbidden`, and SHALL reject requests whose target store id differs from the caller's with `403 Forbidden` via the shared `RequireStore` filter — there SHALL be no per-controller copy of the resolution or scoping logic. Store management actions (`GET`/`PUT`/`DELETE /api/stores/{id}`) SHALL operate only on the caller's own store. The product catalog SHALL remain global master data for authenticated users; only the anonymous storefront is filtered to a store's selected products.

## Acceptance criteria

### Requirement: Caller store resolved from access token claims

The system SHALL resolve the caller's store id from the `StoreId` claim in the access token, without querying the database. The resolution logic SHALL exist in exactly one place (a `ClaimsPrincipal` extension) and SHALL also provide `UserId` resolution from the token.

#### Scenario: Store id present in token

- **WHEN** an authenticated request includes a valid `StoreId` claim
- **THEN** the extension method SHALL return the store id as a `Guid`
- **AND** the request SHALL NOT trigger any database query to resolve the store

#### Scenario: Store id missing from token

- **WHEN** an authenticated request has no `StoreId` claim or the claim is not a valid `Guid`
- **THEN** the extension method SHALL return `null`

#### Scenario: No duplicated resolution helpers

- **WHEN** an authenticated endpoint needs the caller's store id
- **THEN** it SHALL use the shared extension method
- **AND** there SHALL be no per-controller copy of the store resolution logic

### Requirement: POS and management endpoints require a store

The POS and management controllers (`Products`, `Sales`, `Dashboard`, `Stores`) SHALL reject requests from authenticated users who have no store, and SHALL reject requests whose target `storeId` does not match the caller's store.

#### Scenario: User without store is rejected

- **WHEN** an authenticated user without a `StoreId` claim calls a protected multi-tenant endpoint
- **THEN** the response SHALL be `403 Forbidden`

#### Scenario: Cross-store read is rejected

- **WHEN** an authenticated user of store A calls an endpoint with `storeId` = store B
- **THEN** the response SHALL be `403 Forbidden`
- **AND** no data from store B SHALL be returned

#### Scenario: Cross-store write is rejected

- **WHEN** a Manager of store A calls a write endpoint (inventory update, price update, product selection) with `storeId` = store B
- **THEN** the response SHALL be `403 Forbidden`
- **AND** no store B data SHALL be modified

#### Scenario: Same-store request succeeds

- **WHEN** an authenticated user of store A calls an endpoint with `storeId` = store A
- **THEN** the request SHALL be processed normally

### Requirement: Store management actions scoped to the caller's store

The store management actions (`GET`, `PUT`, `DELETE` on `/api/stores/{id}`) SHALL only operate on the caller's own store.

#### Scenario: Reading a foreign store rejected

- **WHEN** an authenticated user of store A calls `GET /api/stores/{id}` where `id` is store B
- **THEN** the response SHALL be `403 Forbidden`

#### Scenario: Updating a foreign store rejected

- **WHEN** a Manager of store A calls `PUT /api/stores/{id}` where `id` is store B
- **THEN** the response SHALL be `403 Forbidden`
- **AND** store B SHALL NOT be modified

#### Scenario: Deleting a foreign store rejected

- **WHEN** a Manager of store A calls `DELETE /api/stores/{id}` where `id` is store B
- **THEN** the response SHALL be `403 Forbidden`
- **AND** store B SHALL NOT be deleted

#### Scenario: Own-store management succeeds

- **WHEN** an authenticated user of store A calls `GET`/`PUT`/`DELETE /api/stores/{id}` where `id` is store A
- **THEN** the request SHALL be processed normally

### Requirement: Shared product catalog is global

The product catalog is shared master data by design (a single `Product` table avoids duplicated products). The authenticated catalog endpoint SHALL return all active products regardless of store, and barcode lookups SHALL resolve any active product. Per-store price and stock SHALL still be resolved for the caller's store when present. Only the storefront (public shop) SHALL be filtered to the store's selected products.

#### Scenario: Catalog contains all active products

- **WHEN** an authenticated user calls `GET /api/products/catalog`
- **THEN** the response SHALL contain all active products from all stores (shared catalog)
- **AND** products created by other stores SHALL be included

#### Scenario: Barcode lookup resolves any product

- **WHEN** an authenticated user scans a barcode belonging to a product of another store
- **THEN** the response SHALL return the product with the caller's store price and stock applied when available

#### Scenario: Barcode lookup for unknown barcode

- **WHEN** an authenticated user scans a barcode that does not exist
- **THEN** the response SHALL be `404 Not Found`

### Requirement: Storefront product detail requires a store context
The anonymous storefront product detail endpoint SHALL require a `subdomain` to resolve the store; without it, the request SHALL be rejected as a client error (`400 Bad Request`). A product SHALL NOT be returned when the store does not exist or is inactive (`404 Not Found`), per the `storefront-unknown-store-contract-126` resolution contract.

#### Scenario: Storefront product lookup without subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/products/{id}` without a `subdomain`
- **THEN** the response SHALL be `400 Bad Request`

#### Scenario: Storefront product lookup with unknown subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/products/{id}` with a subdomain that does not match any store
- **THEN** the response SHALL be `404 Not Found`

#### Scenario: Storefront product lookup with foreign subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/products/{id}` with the subdomain of store A for a product only linked to store B
- **THEN** the response SHALL be `404 Not Found`

#### Scenario: Storefront product lookup with own subdomain
- **WHEN** an anonymous request calls `GET /api/storefront/products/{id}` with the subdomain of the store that links the product
- **THEN** the response SHALL return the product

### Verification checklist

- [ ] Caller store resolved from access token claims — scenarios below stay green
- [ ] POS and management endpoints require a store — scenarios below stay green
- [ ] Store management actions scoped to the caller's store — scenarios below stay green
- [ ] Shared product catalog is global — scenarios below stay green
- [ ] Storefront product detail requires a store context — scenarios below stay green
