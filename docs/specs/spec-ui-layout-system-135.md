---
spec_id: ui-layout-system-135
title: UI Layout System
status: implemented
created: 2026-09-16
---

# Spec: UI Layout System (ui-layout-system-135)

## Purpose

# Layout System

Redesign all 3 layouts (PosLayout, ManagerLayout, PublicLayout) with premium dark-quality aesthetics, full mobile responsiveness, footer component, and improved navigation patterns.

## Design

Migrated verbatim from `openspec/specs/ui/layout-system.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ui-layout-system` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: PosLayout Redesign

PosLayout SHALL use a single top bar with the chrome-dark token containing the Cart Arc logo, the app title, a hamburger button on viewports below 768px, a manager-only inventory action, and a logout action. On mobile (< 768px) the layout MUST NOT render a bottom navigation bar; the pending orders drawer SHALL be toggled from the hamburger button. Placeholder header actions MUST NOT appear.

#### Scenario: Desktop POS layout has dark top bar
- **GIVEN** a cashier opens the POS on a desktop (>= 1024px)
- **WHEN** the PosLayout renders
- **THEN** a dark top bar with the Cart Arc logo, title, and logout action is visible
- **AND** the pending orders sidebar is visible alongside the main content

#### Scenario: Mobile POS layout has no bottom nav
- **GIVEN** a cashier opens the POS on mobile (< 768px)
- **WHEN** the PosLayout renders
- **THEN** no bottom navigation bar is rendered
- **AND** all actions are provided in the top bar

#### Scenario: Mobile hamburger opens pending orders drawer
- **GIVEN** a cashier opens the POS on mobile (< 768px)
- **WHEN** the cashier activates the hamburger button
- **THEN** the pending orders drawer slides in

#### Scenario: No horizontal scroll on any viewport
- **GIVEN** the POS is viewed at any width from 375px to 2560px
- **WHEN** the layout renders
- **THEN** no horizontal scrollbar appears

### Requirement: ManagerLayout Redesign

ManagerLayout SHALL be restructured with a dark sidebar navigation using the chrome-dark token, the Cart Arc logo in the header area, and manager-specific navigation items (Dashboard, Inventory, Orders, SalesHistory, Categories). On mobile (< 768px), the sidebar MUST collapse into a hamburger drawer; a fixed bottom navigation bar MUST NOT be rendered. The top navbar SHALL expose a POS entry using the cash machine icon (`point_of_sale`) on all viewports. The header logout control SHALL use the exit icon (`logout`).

#### Scenario: Manager layout has correct nav items
- **GIVEN** a manager navigates to any manager page
- **WHEN** the ManagerLayout renders
- **THEN** sidebar contains Dashboard, Inventory, Orders, SalesHistory, Categories links

#### Scenario: Manager layout is mobile responsive with hamburger drawer only
- **GIVEN** a manager opens the app on mobile (< 768px)
- **WHEN** the ManagerLayout renders
- **THEN** the sidebar collapses into a hamburger drawer and no fixed bottom navigation bar is rendered

#### Scenario: POS entry is available in the header on all viewports
- **GIVEN** a manager views the ManagerLayout at any viewport size
- **WHEN** the top navbar renders
- **THEN** a `point_of_sale` icon link navigates to the POS root (`/`)

#### Scenario: Logout uses the exit icon
- **GIVEN** a manager views the ManagerLayout
- **WHEN** the header logout control renders
- **THEN** it displays the `logout` icon and signs the user out on click

### Requirement: PublicLayout Redesign

PublicLayout SHALL be redesigned with an editorial-quality header featuring the Cart Arc logo, navigation links (Marketplace, Start Selling, Login), and a full footer with brand info, links, and copyright. The header MUST use glassmorphism on scroll. Mobile MUST have a hamburger menu. The footer MUST NOT render anchors without a real destination (no `href="#"`) and MUST display the current year dynamically.

#### Scenario: Public header has glassmorphism on scroll
- **GIVEN** a user scrolls down on a public page
- **WHEN** the scroll position exceeds 50px
- **THEN** the header background becomes semi-transparent with backdrop-blur

#### Scenario: Public footer has brand info
- **GIVEN** a user scrolls to the bottom of a public page
- **WHEN** the footer renders
- **THEN** the footer contains Cart Arc logo, copyright, and navigation links

#### Scenario: Public footer has no dead links
- **GIVEN** the PublicLayout footer renders
- **WHEN** any rendered anchor in the footer is inspected
- **THEN** no anchor has `href="#"` or an empty destination; every link points to an existing page

#### Scenario: Public footer shows current year
- **GIVEN** the PublicLayout footer renders in year Y
- **WHEN** the copyright line is displayed
- **THEN** it shows "© Y" with the current year instead of a hardcoded year

#### Scenario: Mobile hamburger menu works
- **GIVEN** a user is on mobile (< 768px)
- **WHEN** they tap the hamburger icon
- **THEN** a slide-in menu appears with all navigation links

### Requirement: Global Footer Component

A reusable footer component SHALL be available for use in layouts. The footer MUST include the Cart Arc logo (small), app name, a dynamically computed copyright year, and relevant links. It MUST use surface-container-low background to differentiate from page content. The copyright year MUST be computed at render time and MUST NOT be hardcoded.

#### Scenario: Footer renders in all layouts
- **GIVEN** any page in the application renders
- **WHEN** the layout's footer section renders
- **THEN** a consistent footer with logo, app name, and copyright is visible

#### Scenario: Copyright year is dynamic
- **GIVEN** any layout that renders the footer
- **WHEN** the current year changes
- **THEN** the rendered copyright year reflects the current year without a code change

#### Scenario: Login page copyright uses current year
- **GIVEN** the Login page renders in year Y
- **WHEN** the copyright line is displayed
- **THEN** it shows "© Y ArggonStores" with the current year instead of a hardcoded year

### Requirement: Mobile Navigation Pattern

All layouts SHALL implement a consistent mobile navigation pattern. On viewports < 768px, the desktop sidebar/top-nav MUST be replaced with a bottom tab bar (Manager), a hamburger menu (Public/Manager), or a single top bar (POS). The POS MUST NOT show a bottom tab bar. Touch targets MUST be >= 48x48px.

#### Scenario: Touch targets meet minimum size
- **GIVEN** mobile navigation is displayed
- **WHEN** any nav item is measured
- **THEN** the touch target is >= 48x48px

#### Scenario: Navigation is accessible via keyboard
- **GIVEN** a user navigates with Tab key
- **WHEN** focus reaches the navigation
- **THEN** all nav items are focusable and activatable

### Verification checklist

- [ ] PosLayout Redesign — scenarios below stay green
- [ ] ManagerLayout Redesign — scenarios below stay green
- [ ] PublicLayout Redesign — scenarios below stay green
- [ ] Global Footer Component — scenarios below stay green
- [ ] Mobile Navigation Pattern — scenarios below stay green

