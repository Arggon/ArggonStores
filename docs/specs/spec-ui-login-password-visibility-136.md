---
spec_id: ui-login-password-visibility-136
title: UI Login Password Visibility
status: implemented
created: 2026-09-16
---

# Spec: UI Login Password Visibility (ui-login-password-visibility-136)

## Purpose

A password field the user cannot verify turns every failed login into guesswork: was the password wrong, or was Caps Lock on? This capability adds a show/hide toggle to the login password field so users can confirm what they typed before submitting. Scope: the staff login form's password input; the form's error feedback is owned by `spec-login-error-display-061` and `spec-rate-limit-ui-feedback-086`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/ui/login-password-visibility/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

The login password field SHALL render a visibility toggle inside the input area only while the field has content, and clicking it SHALL switch the input between `type="password"` and `type="text"`, swapping the Material icon between `visibility` and `visibility_off` accordingly. The toggle SHALL be a real button (keyboard operable) with an accessible label that reflects the action ("Mostrar contraseña" / "Ocultar contraseña"). Toggling SHALL NOT alter the bound value, so form submission always sends the typed password regardless of visibility.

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

#### Scenario: Accessible label reflects current action
- **WHEN** the toggle is rendered
- **THEN** its accessible label SHALL read "Ocultar contraseña" while the password is visible and "Mostrar contraseña" while hidden

#### Scenario: Form submission works with visible password
- **WHEN** the password is visible (type="text") and the user submits the form
- **THEN** the login request SHALL include the current password value in plain text
- **AND** the login SHALL succeed with valid credentials

### Verification checklist

- [ ] Show password visibility toggle on login form (incl. accessible-label behavior) — scenarios below stay green
