---
spec_id: storefront-category-filter-120
title: Storefront Category Filter
status: implemented
created: 2026-09-16
---

# Spec: Storefront Category Filter (storefront-category-filter-120)

## Purpose

A store's catalog spans categories (produce, butcher, bakery, ...) and anonymous shoppers need to narrow it without an account or a page reload. This capability covers the anonymous categories endpoint, the dynamically rendered filter chips with an accessible active state, the assistive-technology announcements of every filter change, and the server-side filtering contract that keeps the Blazor frontend from filtering in memory. Invariant: chip semantics (`aria-pressed`) and the visual active style derive from the same selected-category state, so they can never disagree, and every filter change produces a distinct announcement.

*Category filtering interacts with catalog pagination state (URL sync, cancellation, cache keys) owned by `storefront-catalog-pagination-119`; selecting a category resets that spec's page state to page 1.*

## Synopsis

The storefront fetches categories from the anonymous `GET /api/storefront/categories` endpoint, which returns only the store's categories that have at least one active product. The page renders one chip per returned category plus a "Todas" chip that clears the filter; selecting a chip resets the catalog to page 1 and passes the category id to the products endpoint so filtering happens server-side. Every chip is a native toggle button whose `aria-pressed="true"`/`"false"` value and active style derive from the same selected-category state. Product-list updates are announced through an `aria-live="polite"` atomic region whose text names the selected category (or states that all products are shown) and differs on every filter change; a superseded in-flight load writes no announcement.

## Acceptance criteria

### Requirement: Anonymous categories endpoint
The system SHALL expose `GET /api/storefront/categories` as an anonymous endpoint that returns the categories of the storefront's store that have at least one active product.

#### Scenario: Visitor loads the storefront
- **WHEN** an unauthenticated visitor loads the storefront page
- **THEN** the page fetches the category list from the anonymous storefront categories endpoint without requiring a login or API key

#### Scenario: Category with no active products
- **WHEN** a category has no active products in the store
- **THEN** the endpoint does not include that category in its response

### Requirement: Products carry their category id
The storefront product DTO SHALL include the product's category identifier so clients can match products to categories by id.

#### Scenario: Product response includes category id
- **WHEN** the storefront products endpoint returns a product
- **THEN** each product item includes its `CategoryId` alongside `CategoryName`

### Requirement: Server-side category filtering from the frontend
The Blazor storefront service SHALL pass the selected category id as a query parameter to the storefront products endpoint, so filtering is performed server-side.

#### Scenario: Frontend requests a category
- **WHEN** the storefront requests products for a selected category
- **THEN** the service includes the category id in the products request and only products of that category are displayed

### Requirement: Dynamic category filter chips
The storefront SHALL render one filter chip per category returned by the API, plus a "Todas" chip that clears the filter. Category names SHALL NOT be hardcoded in the markup.

#### Scenario: Categories rendered from API
- **WHEN** the storefront page loads and the categories request succeeds
- **THEN** the page shows one chip per returned category in addition to "Todas"

#### Scenario: Categories request fails
- **WHEN** the categories request fails with a non-404 error
- **THEN** the page still shows all products and no category chips, without breaking the page, and the failure is logged
- **AND** a 404 answer maps to the store-not-found state owned by spec-storefront-catalog-pagination-119

### Requirement: Accessible active state
Each filter chip SHALL be a native toggle button whose `aria-pressed` attribute and active visual style are derived from the same selected-category state, with `aria-pressed` rendered explicitly as `"true"` or `"false"`.

#### Scenario: Chip selected
- **WHEN** a category chip is selected
- **THEN** it renders `aria-pressed="true"` with the active style, all other chips render `aria-pressed="false"`, and "Todas" is not active

#### Scenario: Filter cleared
- **WHEN** "Todas" is selected
- **THEN** "Todas" is the only chip with `aria-pressed="true"` and the active style

### Requirement: Product list refresh announcements
The storefront SHALL announce product list updates triggered by category filtering through an `aria-live="polite"` region that announces the full message atomically. Each announcement SHALL name the selected category (or state that all products are shown) and SHALL differ from the previous announcement whenever the filter changes, so assistive technologies announce every filter change even when the product count is unchanged. Announcements SHALL reflect only the currently selected filter: a superseded product load SHALL NOT write an announcement, and the announcement SHALL be published only after the filtered results are rendered.

#### Scenario: Filter applied
- **WHEN** the user selects a category and the filtered product list is rendered
- **THEN** the update is announced via the polite live region without moving focus, naming the selected category and the number of products shown

#### Scenario: All products shown
- **WHEN** the user clears the category filter and the unfiltered product list is rendered
- **THEN** the announcement states that all products are shown, with the number of products displayed

#### Scenario: Consecutive filters with equal product counts
- **WHEN** the user switches between categories that return the same number of products
- **THEN** each announcement names its category, so the announcement text differs between the two filter changes and the live region announces both

#### Scenario: Stale load does not announce
- **WHEN** a filter change supersedes an in-flight product load and the older response arrives after the newer results
- **THEN** the superseded response writes no announcement and the live region reflects only the currently selected filter

### Verification checklist

- [ ] Anonymous categories endpoint — scenarios below stay green
- [ ] Products carry their category id — scenarios below stay green
- [ ] Server-side category filtering from the frontend — scenarios below stay green
- [ ] Dynamic category filter chips — scenarios below stay green
- [ ] Accessible active state — scenarios below stay green
- [ ] Product list refresh announcements — scenarios below stay green

