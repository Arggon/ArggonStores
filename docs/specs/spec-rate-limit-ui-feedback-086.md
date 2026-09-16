---
spec_id: rate-limit-ui-feedback-086
title: Rate Limit UI Feedback
status: implemented
created: 2026-09-16
---

# Spec: Rate Limit UI Feedback (rate-limit-ui-feedback-086)

## Purpose

# Rate Limit UI Feedback

Defines how the login page surfaces rate-limit responses: `Login.razor` catches `ApiException` with status 429 and shows the user a visible message that includes the remaining wait time.

## Design

Migrated verbatim from `openspec/specs/rate-limit-ui-feedback/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`rate-limit-ui-feedback` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Login.razor catches ApiException 429
The login page SHALL catch `ApiException` with `StatusCode == 429` and display the server's error message to the user.

#### Scenario: 429 shows rate-limit message
- **WHEN** `ApiException` with status 429 is thrown during login
- **THEN** the error div SHALL be visible
- **AND** it SHALL display the message from the server (e.g., "Demasiados intentos. Intente nuevamente en 15 minutos")

#### Scenario: Retry-After header shown in message
- **WHEN** the `ApiException` contains a `Retry-After` value (from `ProblemDetails` extensions or response header)
- **THEN** the displayed message SHALL include the remaining wait time in a human-readable format

#### Scenario: Non-429 errors still show generic message
- **WHEN** `ApiException` with status other than 429 is thrown during login
- **THEN** the generic error message "Usuario o contraseña inválidos" SHALL be displayed

### Requirement: Dead ApiError catch removed
The `catch (ApiError ex) when (ex.Status == 429)` block in `Login.razor` SHALL be replaced with `catch (ApiException ex) when (ex.StatusCode == 429)`.

#### Scenario: ApiError catch no longer exists
- **WHEN** `Login.razor` is read
- **THEN** there SHALL be NO reference to `ApiError`
- **AND** `ApiException` SHALL be caught instead

### Verification checklist

- [ ] Login.razor catches ApiException 429 — scenarios below stay green
- [ ] Dead ApiError catch removed — scenarios below stay green

