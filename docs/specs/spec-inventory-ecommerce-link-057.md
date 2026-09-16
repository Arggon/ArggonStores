---
spec_id: inventory-ecommerce-link-057
title: Inventory Ecommerce Link
status: implemented
created: 2026-09-16
---

# Spec: Inventory Ecommerce Link (inventory-ecommerce-link-057)

## Purpose

# Inventory Ecommerce Link

Provide a navigation link from the ManagerLayout to the user's public ecommerce storefront.

## Design

Migrated verbatim from `openspec/specs/inventory-ecommerce-link/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`inventory-ecommerce-link` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

- **WHEN** `StoreService.GetStoreAsync` fails (network or API error)
- **THEN** the button is not rendered
- **AND** the rest of the layout works normally without interruption

#### Scenario: Marketplace disabled in production

- **WHEN** the marketplace is disabled and a manager with an active store opens the ManagerLayout
- **THEN** the "Ver Ecommerce" button is not rendered
- **AND** the rest of the layout works normally without interruption

### Verification checklist

- [ ] "Ver Ecommerce" button in ManagerLayout — scenarios below stay green

