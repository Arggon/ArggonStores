---
spec_id: marketplace-gating-063
title: Marketplace Gating
status: implemented
created: 2026-09-16
---

# Spec: Marketplace Gating (marketplace-gating-063)

## Purpose

# Marketplace Gating

Config-driven control that hides marketplace navigation and blocks marketplace routes in production environments while leaving local development unchanged.

## Design

Migrated verbatim from `openspec/specs/marketplace-gating/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`marketplace-gating` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Marketplace availability is config-driven

The marketplace (e-commerce area of the app) SHALL be controlled by a configuration flag (`Features:Marketplace:Enabled`). When the flag is not present in configuration, the marketplace SHALL be enabled by default.

#### Scenario: Flag not present in configuration

- **WHEN** the application loads without `Features:Marketplace:Enabled` in its configuration
- **THEN** the marketplace is enabled

#### Scenario: Flag set to false

- **WHEN** `Features:Marketplace:Enabled` is set to `false`
- **THEN** the marketplace is disabled

#### Scenario: Flag set to true

- **WHEN** `Features:Marketplace:Enabled` is set to `true`
- **THEN** the marketplace is enabled

### Requirement: Marketplace navigation hidden when disabled

When the marketplace is disabled, the app SHALL not render any navigation link pointing to a marketplace page. This includes the public layout links (header logo home link, "Tiendas" link, mobile menu "Inicio" and "Tiendas" links, footer brand and "Marketplace"/"Tiendas" links) and the "Ver Ecommerce" button in the manager layout.

#### Scenario: User opens the public layout while marketplace is disabled

- **WHEN** the marketplace is disabled and the user views any page using the public layout
- **THEN** no link to `/marketplace` or `/marketplace/stores` is rendered in the header, mobile menu, or footer

#### Scenario: User opens the public layout while marketplace is enabled

- **WHEN** the marketplace is enabled and the user views any page using the public layout
- **THEN** the marketplace navigation links render exactly as before

#### Scenario: Manager opens the manager layout while marketplace is disabled

- **WHEN** the marketplace is disabled and a manager with an active store opens the manager layout
- **THEN** the "Ver Ecommerce" button is not rendered

### Requirement: Marketplace routes blocked when disabled

When the marketplace is disabled, direct access to any marketplace route SHALL redirect the user to `/`. Marketplace routes include `/marketplace`, `/marketplace/stores`, `/marketplace/stores/{subdomain}`, `/marketplace/stores/{subdomain}/detail`, `/marketplace/create-store`, `/marketplace/start-selling`, and the storefront alias `/storefront/{subdomain}`.

#### Scenario: User navigates directly to a marketplace route while disabled

- **WHEN** the marketplace is disabled and the user navigates (by URL or in-app link) to `/marketplace` or any other marketplace route
- **THEN** the user is redirected to `/`

#### Scenario: User navigates directly to the storefront alias while disabled

- **WHEN** the marketplace is disabled and the user navigates to `/storefront/{subdomain}`
- **THEN** the user is redirected to `/`

#### Scenario: User navigates to a marketplace route while enabled

- **WHEN** the marketplace is enabled and the user navigates to any marketplace route
- **THEN** the route renders normally without redirection

### Verification checklist

- [ ] Marketplace availability is config-driven — scenarios below stay green
- [ ] Marketplace navigation hidden when disabled — scenarios below stay green
- [ ] Marketplace routes blocked when disabled — scenarios below stay green

