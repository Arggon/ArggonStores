---
spec_id: conditional-login-button-035
title: Conditional Login Button
status: implemented
created: 2026-09-16
---

# Spec: Conditional Login Button (conditional-login-button-035)

## Purpose

# Conditional Login Button

Hide the "Iniciar Sesión" (Sign In) button in the navbar when the user is on the login page, to avoid redundancy and improve the navigation experience.

## Design

Migrated verbatim from `openspec/specs/conditional-login-button/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`conditional-login-button` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Hide "Iniciar Sesión" button on the login page

The PublicLayout navbar SHALL hide the "Iniciar Sesión" button when the user is on the `/login` route.

#### Scenario: User is on the login page

- **WHEN** the active route is `/login`
- **THEN** the "Iniciar Sesión" button is not rendered in the desktop navbar nor in the mobile menu

#### Scenario: User navigates to another public page

- **WHEN** the active route is NOT `/login` (e.g., `/marketplace`, `/marketplace/stores`, etc.)
- **THEN** the "Iniciar Sesión" button is displayed normally

#### Scenario: SPA navigation without reload

- **WHEN** the user navigates from `/login` to `/marketplace` via internal navigation (without a page reload)
- **THEN** the button reappears in the navbar

### Verification checklist

- [ ] Hide "Iniciar Sesión" button on the login page — scenarios below stay green

