---
spec_id: storefront-catalog-pagination-119
title: Storefront Catalog Pagination
status: implemented
created: 2026-09-16
---

# Spec: Storefront Catalog Pagination (storefront-catalog-pagination-119)

## Purpose

The storefront product grid serves up to hundreds of products per store, far more than one page of 24 items. This capability defines how shoppers move through those pages: the pager controls, the URL state that makes a paginated view shareable, the loading feedback during a page transition, and the client-side protections (request cancellation, staleness guard, per-combination cache keys) that keep the grid from ever showing results of a page or filter the shopper already left. Invariant: the grid always reflects the shopper's most recent page selection, and a shared URL always reproduces the page it names.

*This spec owns client-side catalog pagination state (URL sync, cache keys, cancellation). The shared pager component itself is owned by `shared-pager-navigation-102`; API-side pagination semantics are owned by `server-side-pagination-096`.*

## Synopsis

The storefront renders a Previous/Next pager with a "showing page X of Y" indicator whenever the product response reports more than one page, hiding it entirely on single-page results. The current page lives in the URL `page` query parameter: user-driven page changes push a history entry, and opening a URL with `?page=N` loads page N, clamped to the valid `1..TotalPages` range after the first load reveals the real total. Each page change cancels the previous in-flight product request and discards any response whose request id no longer matches the latest one. While a transition is in flight the pager is marked busy and disabled and the grid keeps its loading indicator. The store's public data is fetched exactly once per page visit, before the first catalog load, and is never re-fetched by pagination, search, or filter changes. Cached product entries are keyed by page, search term, and category, so one combination can never serve another.

## Acceptance criteria

### Requirement: Storefront catalog exposes pagination controls
The storefront product grid SHALL render pagination controls (Previous/Next buttons and a "showing page X of Y" indicator) whenever the product response reports more than one page. The controls SHALL be keyboard-accessible and wrapped in a labeled navigation region, with the current page marked via `aria-current="page"`.

#### Scenario: Shopper navigates to page 2
- **WHEN** a shopper views a store with more than one page of products and selects "Next"
- **THEN** the grid SHALL display the products of page 2
- **AND** the page indicator SHALL show the new current page and total page count

#### Scenario: Single page hides controls
- **WHEN** the product response reports one page or fewer
- **THEN** the pagination controls SHALL NOT be rendered (single-page hiding behavior owned by spec-shared-pager-navigation-102)

#### Scenario: Page bounds are enforced
- **WHEN** the shopper is on the first or last page
- **THEN** the Previous or Next control respectively SHALL be disabled and SHALL NOT trigger a request

### Requirement: Pagination state is reflected in the URL
The storefront SHALL keep the current page in the URL query string so a paginated view can be shared and restored. Changing pages SHALL update the URL, and opening a storefront URL with a `page` parameter SHALL load that page (clamped to a valid range).

#### Scenario: Shared URL opens the requested page
- **WHEN** a shopper opens a storefront URL that includes `?page=3`
- **THEN** the catalog SHALL load and display page 3 of that store's products

#### Scenario: Invalid page is clamped
- **WHEN** a shopper opens a storefront URL with a `page` value below 1 or above the total page count
- **THEN** the catalog SHALL clamp the page to the nearest valid page and load it

### Requirement: Stale product requests are cancelled and out-of-order responses discarded
When the page, search term, or category filter changes while a product request is in flight, the storefront SHALL cancel the previous in-flight request via a cancellation token and SHALL discard any response that no longer matches the current page/filter state, so the grid never displays stale results.

#### Scenario: Rapid page changes render only the final page
- **WHEN** the shopper changes pages twice in quick succession
- **THEN** only the response matching the latest selected page SHALL be applied to the grid
- **AND** any earlier in-flight response SHALL be ignored

#### Scenario: Cancellation stops processing stale responses
- **WHEN** a product request is cancelled because the page or filter changed
- **THEN** the component SHALL NOT apply the cancelled request's results or surface its cancellation as an error to the shopper

### Requirement: Pagination shows a loading state
While a page transition is in flight, the storefront SHALL keep the existing loading indicator visible (or an equivalent in-progress affordance on the pager) so the shopper knows new products are being fetched.

#### Scenario: Loading indicator during page change
- **WHEN** a page change request is in flight
- **THEN** the grid SHALL indicate loading state until the new page's products are applied or an error is shown

### Requirement: Store branding data is loaded once per page visit
The storefront SHALL fetch the store's public data (branding, layout information) exactly once per page visit, during component initialization, and SHALL NOT re-fetch it as part of catalog loads triggered by search terms, category filters, pagination, or URL state changes. Catalog loads SHALL reuse the store data loaded at initialization.

#### Scenario: Store fetched once despite multiple catalog loads
- **WHEN** a shopper types a search term, changes the category filter, and paginates within a single page visit
- **THEN** the storefront SHALL have fetched the store's public data exactly once, during initialization
- **AND** each catalog load SHALL NOT trigger an additional store fetch

#### Scenario: Deep link renders branding correctly
- **WHEN** a shopper opens a storefront URL that includes catalog state (e.g. `?page=3` or a search term)
- **THEN** the store's public data SHALL be loaded during initialization before the first catalog load
- **AND** the page SHALL render with correct branding alongside the requested catalog page

### Requirement: Cache entries are scoped per page and filter combination
Client-side caching of storefront products SHALL include the page number together with the search term and category filter in the cache key, so a cached entry for one page/filter combination SHALL never be served for another.

#### Scenario: Cached page is not reused for another page
- **WHEN** page 1 results are cached and the shopper requests page 2
- **THEN** page 2 SHALL be fetched from the API rather than served from the page-1 cache entry

### Requirement: Catalog load failures degrade gracefully
When a product load fails for a reason other than an unknown store, the storefront SHALL surface a transient error message in the catalog area, keep any previously rendered products and the pager visible, and allow the shopper to retry. When the products or categories request answers HTTP 404 (the uniform unknown-store contract), the storefront SHALL replace the catalog area (chips, grid, pager, cart) with the "Tienda no encontrada" empty state. A cancelled in-flight load (superseded request or page disposal) SHALL NOT surface any error.

#### Scenario: Transient product-load failure
- **WHEN** the products request fails with a non-404 error
- **THEN** the catalog area shows the error message "No se pudieron cargar los productos. Intenta de nuevo más tarde."
- **AND** the failure is logged for diagnostics

#### Scenario: Unknown store shows the not-found state
- **WHEN** the products or categories request answers HTTP 404 for the visited subdomain
- **THEN** the storefront renders the "Tienda no encontrada" empty state instead of an empty grid

#### Scenario: Cancellation is not surfaced as an error
- **WHEN** an in-flight product load is cancelled by a newer load or by page disposal
- **THEN** no error message is shown and the UI state is left as-is

### Verification checklist

- [ ] Storefront catalog exposes pagination controls — scenarios below stay green
- [ ] Pagination state is reflected in the URL — scenarios below stay green
- [ ] Stale product requests are cancelled and out-of-order responses discarded — scenarios below stay green
- [ ] Pagination shows a loading state — scenarios below stay green
- [ ] Store branding data is loaded once per page visit — scenarios below stay green
- [ ] Cache entries are scoped per page and filter combination — scenarios below stay green
- [ ] Catalog load failures degrade gracefully — scenarios below stay green

