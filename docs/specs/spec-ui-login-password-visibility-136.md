---
spec_id: ui-login-password-visibility-136
title: UI Login Password Visibility
status: implemented
created: 2026-09-16
---

# Spec: UI Login Password Visibility (ui-login-password-visibility-136)

## Purpose

# Login Password Visibility

Provide a visibility toggle for the password field on the login form that allows the user to see the typed password in plain text.

## Design

Migrated verbatim from `openspec/specs/ui/login-password-visibility/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ui-login-password-visibility` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Show password visibility toggle on login form

The login form SHALL provide a visibility toggle for the password field that allows the user to see the typed password in plain text.

#### Scenario: Toggle icon hidden when password field is empty
- **WHEN** the password field is empty
- **THEN** the visibility toggle icon SHALL NOT be displayed

#### Scenario: Toggle icon visible when password has content
- **WHEN** the password field has at least one character
- **THEN** a visibility toggle icon SHALL be displayed inside the password input area

#### Scenario: Click toggle to show password
- **WHEN** the user clicks the visibility toggle while the password is hidden (type="password")
- **THEN** the input type SHALL change to "text", revealing the password
- **AND** the toggle icon SHALL change to `visibility_off`

#### Scenario: Click toggle to hide password
- **WHEN** the user clicks the visibility toggle while the password is visible (type="text")
- **THEN** the input type SHALL change to "password", hiding the password
- **AND** the toggle icon SHALL change to `visibility`

#### Scenario: Toggle is keyboard accessible
- **WHEN** the user focuses the toggle button and presses Enter or Space
- **THEN** the password visibility SHALL toggle, same as click behavior

#### Scenario: Form submission works with visible password
- **WHEN** the password is visible (type="text") and the user submits the form
- **THEN** the login request SHALL include the current password value in plain text
- **AND** the login SHALL succeed with valid credentials

### Verification checklist

- [ ] Show password visibility toggle on login form — scenarios below stay green

