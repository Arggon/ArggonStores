---
spec_id: login-error-display-061
title: Login Error Display
status: implemented
created: 2026-09-16
---

# Spec: Login Error Display (login-error-display-061)

## Purpose

# Login Error Display

Display login error messages in a container that is always present in the DOM, toggling visibility without causing layout shift and ensuring accessibility for screen readers.

## Design

Migrated verbatim from `openspec/specs/login-error-display/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`login-error-display` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Login error message display

The system SHALL display login error messages in a container that is always present in the DOM, toggling visibility without causing layout shift. The container SHALL be accessible to screen readers.

#### Scenario: Error appears after failed login
- **WHEN** the user submits invalid credentials
- **THEN** the error container SHALL become visible with a fade-in transition
- **AND** the screen reader SHALL announce the error message
- **AND** no other content on the page SHALL shift position

#### Scenario: Error clears on new attempt
- **WHEN** the user submits credentials again after a failed attempt
- **THEN** the error container SHALL fade out before the new request completes
- **AND** no other content on the page SHALL shift position

#### Scenario: No error on page load
- **WHEN** the login page is loaded for the first time
- **THEN** the error container SHALL be present in the DOM but invisible
- **AND** SHALL NOT capture clicks, focus, or text selection

#### Scenario: Screen reader announces error
- **WHEN** the error message text changes from empty to a non-empty string
- **THEN** the screen reader SHALL announce the new error message within a polite time frame

### Verification checklist

- [ ] Login error message display — scenarios below stay green

