---
spec_id: pos-navigation-076
title: POS Navigation
status: implemented
created: 2026-09-16
---

# Spec: POS Navigation (pos-navigation-076)

## Purpose

# pos-navigation

Defines the POS (PosLayout) navigation surfaces: a single top bar with only functional actions (brand, manager-only inventory, logout) on all breakpoints, and the explicit absence of a bottom navigation bar and placeholder header actions.

## Design

Migrated verbatim from `openspec/specs/pos-navigation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`pos-navigation` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: POS top bar actions
The POS top bar SHALL render the Cart Arc logo and explicit app title, a hamburger button on viewports below 768px only, a manager-only inventory action, and a logout action. Placeholder actions MUST NOT be rendered.

#### Scenario: Top bar renders core brand elements
- **WHEN** a user opens the POS on any viewport
- **THEN** the top bar shows the Cart Arc logo and the app title
- **AND** a hamburger button is visible only on viewports below 768px

#### Scenario: Manager sees inventory action
- **GIVEN** an authenticated manager opens the POS
- **WHEN** the top bar renders
- **THEN** an inventory action that navigates to `/inventory` is visible

#### Scenario: Cashier does not see inventory action
- **GIVEN** an authenticated non-manager cashier opens the POS
- **WHEN** the top bar renders
- **THEN** no inventory action is visible

#### Scenario: Logout action clears the session
- **GIVEN** an authenticated user opens the POS
- **WHEN** the user activates the logout action in the top bar
- **THEN** the session is cleared and the user is redirected to `/login`

#### Scenario: No placeholder header actions
- **GIVEN** the POS top bar renders on any viewport
- **WHEN** the header controls are enumerated
- **THEN** every control has a working action and no decorative placeholder controls exist

### Requirement: No bottom navigation bar
The POS layout SHALL NOT render a bottom navigation bar on any viewport. All top-level navigation actions SHALL live in the top bar.

#### Scenario: Mobile POS has no bottom bar
- **GIVEN** a user opens the POS on a viewport below 768px
- **WHEN** the layout renders
- **THEN** no bottom navigation bar is rendered
- **AND** the main content is not padded to clear a fixed bottom bar

#### Scenario: Mobile pending orders drawer is still reachable
- **GIVEN** a user opens the POS on a viewport below 768px
- **WHEN** the user activates the hamburger button
- **THEN** the pending orders drawer slides in and can be closed via the backdrop or Escape

### Verification checklist

- [ ] POS top bar actions — scenarios below stay green
- [ ] No bottom navigation bar — scenarios below stay green

