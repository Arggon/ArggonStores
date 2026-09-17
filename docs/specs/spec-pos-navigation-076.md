---
spec_id: pos-navigation-076
title: POS Navigation
status: implemented
created: 2026-09-16
---

# Spec: POS Navigation (pos-navigation-076)

## Purpose

Define the POS (PosLayout) navigation surfaces: a single top bar with only functional
actions on all breakpoints, and the explicit absence of a bottom navigation bar and
placeholder header actions. The POS is operated by cashiers on touch terminals and
phones, so every persistent control must be reachable with one tap and nothing may
exist that only looks like a control. Authentication gating of the POS route itself is
part of this capability; session and refresh behavior is owned by
`session-persistence-100` and its family.

*Migrated verbatim from `openspec/specs/pos-navigation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); synopsis and error paths rewritten
per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

The POS renders one persistent top bar containing the Cart Arc logo, the app title
"ArggonStores POS", the cash-shift status badge, a hamburger button visible only below
768px, a manager-only inventory link, and a logout button; no placeholder or
decorative controls are rendered. There is no bottom navigation bar on any viewport —
all top-level navigation lives in the top bar and the sidebar. Below 768px the sidebar
is off-canvas and opens via the hamburger; it closes through the backdrop or Escape.
The pending orders content of the sidebar renders only while the user is
authenticated. When the POS layout initializes without an authenticated session it
redirects to `/login`.

## Acceptance criteria

### Requirement: POS top bar actions
The POS top bar SHALL render the Cart Arc logo and explicit app title, the cash-shift status badge, a hamburger button on viewports below 768px only, a manager-only inventory action, and a logout action. Placeholder actions MUST NOT be rendered.

#### Scenario: Top bar renders core brand elements
- **WHEN** a user opens the POS on any viewport
- **THEN** the top bar shows the Cart Arc logo and the app title
- **AND** a hamburger button is visible only on viewports below 768px

#### Scenario: Shift status is always reachable
- **WHEN** any authenticated user views the POS top bar on any viewport
- **THEN** the cash-shift status badge is rendered as a functional control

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

### Requirement: Unauthenticated POS access redirects to login
When the POS layout initializes without an authenticated session, the layout SHALL redirect to `/login` instead of rendering POS content.

#### Scenario: Opening the POS without a session
- **WHEN** the POS layout initializes and the authentication state reports no active session
- **THEN** the user is redirected to `/login` and no POS page content is served

### Verification checklist

- [ ] POS top bar actions — scenarios below stay green
- [ ] No bottom navigation bar — scenarios below stay green
- [ ] Unauthenticated POS access redirects to login — scenarios below stay green
