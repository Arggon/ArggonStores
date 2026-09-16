---
spec_id: login-error-display-061
title: Login Error Display
status: implemented
created: 2026-09-16
---

# Spec: Login Error Display (login-error-display-061)

## Purpose

Conditionally rendered error blocks shift the login form down when they appear, and errors that mount/unmount from the DOM are invisible to screen readers mid-announcement. This capability makes the login error area a permanent, reserved region of the page whose visibility (opacity) and announced content change without moving any other element. Scope: the staff login page's error container and its lifecycle; which message text appears for which failure is owned by `spec-rate-limit-ui-feedback-086`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/login-error-display/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

The login page SHALL render its error container unconditionally in the DOM, toggling only its opacity (with a 300 ms transition) so no other content shifts position in either direction. The container SHALL carry `role="alert"` and `aria-live="polite"` so screen readers announce the message when it changes. While no error is displayed the container SHALL be visually hidden and SHALL NOT intercept clicks or text selection (`pointer-events` disabled). A previous error SHALL be cleared synchronously when the user submits again or focuses an input, and an unexpected (non-API) failure's message SHALL auto-clear after 5 seconds, with any pending hide timer cancelled by a newer error or submit.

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

#### Scenario: Error clears when an input receives focus
- **WHEN** an error is displayed and the user focuses the username or password field
- **THEN** the pending auto-hide timer SHALL be cancelled and the error SHALL clear immediately

#### Scenario: No error on page load
- **WHEN** the login page is loaded for the first time
- **THEN** the error container SHALL be present in the DOM but invisible
- **AND** SHALL NOT capture clicks, focus, or text selection

#### Scenario: Screen reader announces error
- **WHEN** the error message text changes from empty to a non-empty string
- **THEN** the screen reader SHALL announce the new error message within a polite time frame

### Verification checklist

- [ ] Login error message display (incl. focus-clears-error path) — scenarios below stay green
