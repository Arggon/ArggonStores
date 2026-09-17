---
spec_id: conditional-login-button-035
title: Conditional Login Button
status: implemented
created: 2026-09-16
---

# Spec: Conditional Login Button (conditional-login-button-035)

## Purpose

On the login page the navbar's "Iniciar Sesión" button points at the page the user is already on — a redundant, confusing affordance. This capability hides the button while the active route is `/login` and restores it everywhere else, so the affordance tracks the route instead of the layout. Scope: the `Iniciar Sesión` links in the public layout (desktop nav, mobile menu, footer). Marketplace navigation links inside the same layout are governed by `spec-marketplace-gating-063`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/conditional-login-button/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

The public layout SHALL hide every "Iniciar Sesión" link — desktop navbar, mobile menu, and footer — when the active route's absolute path equals `/login` (comparison is case-insensitive and tolerant of a trailing slash), and SHALL show them on every other route. The condition SHALL be re-evaluated on every SPA navigation event (no page reload required) so the button disappears and reappears as the user moves to and from `/login`.

## Acceptance criteria

### Requirement: Hide "Iniciar Sesión" button on the login page

The PublicLayout navbar SHALL hide the "Iniciar Sesión" button when the user is on the `/login` route.

#### Scenario: User is on the login page
- **WHEN** the active route is `/login` (including `/login/` or `/LOGIN` — the path comparison is trailing-slash tolerant and case-insensitive)
- **THEN** the "Iniciar Sesión" button is not rendered in the desktop navbar, the mobile menu, nor the footer

#### Scenario: User navigates to another public page
- **WHEN** the active route is NOT `/login` (e.g., `/marketplace`, `/marketplace/stores`, etc.)
- **THEN** the "Iniciar Sesión" button is displayed normally in all three placements

#### Scenario: SPA navigation without reload
- **WHEN** the user navigates from `/login` to `/marketplace` via internal navigation (without a page reload)
- **THEN** the button reappears in the navbar — the layout subscribes to location changes and re-evaluates the condition

### Verification checklist

- [ ] Hide "Iniciar Sesión" button on the login page — scenarios below stay green
