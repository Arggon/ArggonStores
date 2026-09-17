---
spec_id: rate-limit-ui-feedback-086
title: Rate Limit UI Feedback
status: implemented
created: 2026-09-16
---

# Spec: Rate Limit UI Feedback (rate-limit-ui-feedback-086)

## Purpose

The login endpoint sits behind a fixed-window rate limiter (5 attempts per 15 minutes by default), and a bare 429 would read as "wrong password" — pushing locked-out users into retry loops that extend their lockout. This capability makes the login page distinguish 429 responses and surface the server's remaining-wait message verbatim. Scope: the staff login page's handling of `ApiException`; the server-side limiter behavior (policies, windows, `Retry-After` header) is API platform territory, and the error container's presentation rules are owned by `spec-login-error-display-061`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/rate-limit-ui-feedback/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

The login page SHALL catch `ApiException` with `StatusCode == 429` and display the server's error message — which embeds the remaining wait time in human-readable Spanish (e.g. "Demasiados intentos. Intente nuevamente en 15 minutos") — in the login error container. Any other `ApiException` (including 401 for bad credentials) SHALL show the generic message "Usuario o contraseña inválidos" with no server detail. An unexpected non-HTTP failure SHALL show the same generic message and auto-clear it after 5 seconds. The page SHALL contain no reference to the retired `ApiError` type; all HTTP failures arrive as `ApiException` (see `spec-api-client-error-handling-001`).

## Acceptance criteria

### Requirement: Login.razor catches ApiException 429
The login page SHALL catch `ApiException` with `StatusCode == 429` and display the server's error message to the user.

#### Scenario: 429 shows rate-limit message
- **WHEN** `ApiException` with status 429 is thrown during login
- **THEN** the error div SHALL be visible
- **AND** it SHALL display the message from the server (e.g., "Demasiados intentos. Intente nuevamente en 15 minutos")
- **AND** the message SHALL remain visible (no 5-second auto-hide) until the user submits again or focuses an input

#### Scenario: 429 with empty server message falls back
- **WHEN** the `ApiException` with status 429 carries an empty message
- **THEN** the fallback message "Demasiados intentos. Intente nuevamente más tarde." SHALL be displayed

#### Scenario: Retry-After wait time shown in message
- **WHEN** the server rejects the request at the rate limiter
- **THEN** the 429 response body SHALL carry the wait already composed in human-readable form (from the `Retry-After` lease metadata or the configured window), and the displayed message SHALL include it (e.g. "…en 90 segundos" / "…en 15 minutos")

#### Scenario: Non-429 errors still show generic message
- **WHEN** `ApiException` with status other than 429 is thrown during login
- **THEN** the generic error message "Usuario o contraseña inválidos" SHALL be displayed
- **AND** the server's response detail SHALL NOT be shown to the user (it is logged instead)

#### Scenario: Unexpected failure shows generic message and auto-hides
- **WHEN** a non-HTTP exception (network outage, unhandled error) interrupts login
- **THEN** the generic message SHALL be displayed
- **AND** it SHALL be cleared automatically after 5 seconds

### Requirement: Dead ApiError catch removed
The `catch (ApiError ex) when (ex.Status == 429)` block in `Login.razor` SHALL be replaced with `catch (ApiException ex) when (ex.StatusCode == 429)`.

#### Scenario: ApiError catch no longer exists
- **WHEN** `Login.razor` is read
- **THEN** there SHALL be NO reference to `ApiError`
- **AND** `ApiException` SHALL be caught instead

### Verification checklist

- [ ] Login.razor catches ApiException 429 (incl. fallback, generic, and auto-hide paths) — scenarios below stay green
- [ ] Dead ApiError catch removed — scenarios below stay green
