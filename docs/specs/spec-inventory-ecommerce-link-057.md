---
spec_id: inventory-ecommerce-link-057
title: Inventory Ecommerce Link
status: implemented
created: 2026-09-16
---

# Spec: Inventory Ecommerce Link (inventory-ecommerce-link-057)

## Purpose

Give the store manager a one-click path from the manager back office to their own public storefront, so they can see the shop customers see without copying URLs. The link lives in the ManagerLayout header, resolves the store subdomain once per layout initialization, and stays out of the way when the marketplace feature is disabled or the subdomain cannot be resolved. Invariant: the link never appears for a store without a resolvable subdomain.

## Synopsis

During ManagerLayout initialization for an authenticated manager, the layout SHALL resolve the store subdomain via `StoreService.GetStoreAsync(AuthState.StoreId)`. When resolution yields a subdomain and the marketplace feature flag is enabled, the header SHALL render a "Ver Ecommerce" link to `/marketplace/stores/{subdomain}`. When resolution returns no subdomain, or the marketplace feature is disabled, the link SHALL NOT be rendered and the rest of the layout SHALL be unaffected. Clicking the link SHALL open the manager's public storefront in the same browser context.

## Acceptance criteria

### Requirement: "Ver Ecommerce" button in ManagerLayout

The ManagerLayout SHALL show a button in the header with the text "Ver Ecommerce" that redirects the authenticated user to their active public store.

The destination link SHALL be `/marketplace/stores/{subdomain}` where `{subdomain}` is the subdomain of the store associated with the authenticated user.

The subdomain SHALL be resolved by calling `StoreService.GetStoreAsync(AuthState.StoreId)` during layout initialization.

If subdomain resolution fails, the button SHALL be hidden gracefully without disrupting the layout experience.

When the marketplace is disabled (see `marketplace-gating`), the button SHALL not be rendered.

#### Scenario: Authenticated user with a store enters the ManagerLayout

- **WHEN** the ManagerLayout initializes and `AuthState.StoreId` has a value
- **THEN** the layout calls `StoreService.GetStoreAsync(AuthState.StoreId)` to obtain the `StoreDto`
- **AND** it extracts the `Subdomain` from the result
- **AND** it renders the "Ver Ecommerce" button with href `/marketplace/stores/{subdomain}`

#### Scenario: Authenticated user clicks "Ver Ecommerce"

- **WHEN** the user clicks the "Ver Ecommerce" button
- **THEN** the browser navigates to `/marketplace/stores/{subdomain}` showing the storefront of their store

#### Scenario: Error resolving the subdomain

- **WHEN** `StoreService.GetStoreAsync` completes but returns no store payload (API reports failure or unknown store)
- **THEN** the button is not rendered
- **AND** the rest of the layout works normally without interruption

> **Known gap (recorded per ADR-0001, rule 3):** when `GetStoreAsync` *throws*
> (network error, non-success status), `ManagerLayout.OnInitializedAsync` has no
> try/catch around the call, so the exception propagates and the whole layout fails
> to initialize — the graceful "hide the button" behavior only covers the
> non-throwing path above. Candidate follow-up: wrap subdomain resolution so a
> thrown error degrades to a hidden button.

#### Scenario: Marketplace disabled in production

- **WHEN** the marketplace is disabled and a manager with an active store opens the ManagerLayout
- **THEN** the "Ver Ecommerce" button is not rendered
- **AND** the rest of the layout works normally without interruption

### Verification checklist

- [ ] "Ver Ecommerce" button in ManagerLayout — scenarios below stay green

