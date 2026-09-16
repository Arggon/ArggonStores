---
spec_id: marketplace-gating-063
title: Marketplace Gating
status: implemented
created: 2026-09-16
---

# Spec: Marketplace Gating (marketplace-gating-063)

## Purpose

The marketplace (e-commerce area) ships before it is meant to be publicly usable in production, so the platform needs a kill switch: hide all marketplace navigation, block all marketplace routes, and leave local development untouched — without forking the app into two builds. This capability implements that switch as a single configuration flag consumed by one feature-flag service, one layout, and one route guard. Scope: navigation and route gating only; the marketplace pages' own behavior is out of scope, and the login-button visibility rule in the same layout is owned by `spec-conditional-login-button-035`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/marketplace-gating/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

Marketplace availability SHALL be driven by the `Features:Marketplace:Enabled` configuration flag, defaulting to enabled when the flag is absent. When disabled, the public layout SHALL render no marketplace navigation (header logo/home link, "Tiendas" link, mobile menu marketplace links, footer brand and "Tiendas" links) and the manager layout SHALL hide the "Ver Ecommerce" button; when enabled, all render exactly as before. When disabled, any route marked as a marketplace route — `/marketplace`, `/marketplace/stores`, `/marketplace/stores/{subdomain}`, store detail, `/marketplace/create-store`, `/marketplace/start-selling`, and the `/storefront/{subdomain}` alias — SHALL redirect the user to `/` via in-app navigation (history entry replaced); when enabled, all render normally. The guard SHALL re-evaluate on every navigation, so flipping the flag takes effect without a redeploy of client logic.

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

#### Scenario: Manager without an active store never sees the button
- **WHEN** a manager with no active store selected opens the manager layout (regardless of the flag)
- **THEN** the "Ver Ecommerce" button is not rendered (it requires both an active store and an enabled marketplace)

### Requirement: Marketplace routes blocked when disabled

When the marketplace is disabled, direct access to any marketplace route SHALL redirect the user to `/`. Marketplace routes include `/marketplace`, `/marketplace/stores`, `/marketplace/stores/{subdomain}`, `/marketplace/stores/{subdomain}/detail`, `/marketplace/create-store`, `/marketplace/start-selling`, and the storefront alias `/storefront/{subdomain}`.

#### Scenario: User navigates directly to a marketplace route while disabled
- **WHEN** the marketplace is disabled and the user navigates (by URL or in-app link) to `/marketplace` or any other marketplace route
- **THEN** the route guard rejects the navigation and the user is redirected to `/` (in-app navigation with the history entry replaced, so Back does not bounce back into the blocked route)

#### Scenario: User navigates directly to the storefront alias while disabled
- **WHEN** the marketplace is disabled and the user navigates to `/storefront/{subdomain}`
- **THEN** the user is redirected to `/`

#### Scenario: Re-enabled flag unblocks routes without reload
- **WHEN** the flag flips back to enabled and the route parameters are re-evaluated
- **THEN** marketplace routes render normally again without redirection

#### Scenario: User navigates to a marketplace route while enabled
- **WHEN** the marketplace is enabled and the user navigates to any marketplace route
- **THEN** the route renders normally without redirection

### Verification checklist

- [ ] Marketplace availability is config-driven — scenarios below stay green
- [ ] Marketplace navigation hidden when disabled (incl. no-active-store manager path) — scenarios below stay green
- [ ] Marketplace routes blocked when disabled (incl. redirect-replace and re-enable paths) — scenarios below stay green
