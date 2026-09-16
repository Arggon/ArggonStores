---
spec_id: api-client-error-handling-001
title: API Client Error Handling
status: implemented
created: 2026-09-16
---

# Spec: API Client Error Handling (api-client-error-handling-001)

## Purpose

# API Client Error Handling

Defines how `ApiClient` surfaces API failures: every HTTP method throws `ApiException` instead of `InvalidOperationException` on non-2xx responses, and a 401 on authenticated requests triggers a silent token refresh with retry before falling back to logout and redirect to `/login`.

## Design

Migrated verbatim from `openspec/specs/api-client-error-handling/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`api-client-error-handling` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: ApiClient throws ApiException
All HTTP methods in `ApiClient` — including `GetRawAsync` and `PostRawAsync` — SHALL throw `ApiException` instead of `InvalidOperationException` when the response status code is not successful.

#### Scenario: Non-success status throws ApiException
- **WHEN** the API returns any non-2xx status code
- **THEN** `ApiClient` SHALL throw `ApiException` with the status code, response body, and message from the server

#### Scenario: Raw methods throw ApiException
- **WHEN** `GetRawAsync` or `PostRawAsync` receives any non-2xx status code
- **THEN** `ApiException` SHALL be thrown with the status code, response body, and `Retry-After` header (when present)
- **AND** `InvalidOperationException` SHALL NOT be thrown

#### Scenario: Raw methods handle 401 like other authenticated methods
- **WHEN** `GetRawAsync` or `PostRawAsync` receives `401`
- **THEN** the token refresh SHALL be attempted and the request retried with the new token
- **AND** if the refresh fails, the user SHALL be logged out and redirected to `/login`

#### Scenario: ProblemDetails preserved in ApiException
- **WHEN** the API returns a `ProblemDetails` JSON body (RFC 7807)
- **THEN** `ApiException.TryGetProblemDetails()` SHALL return the parsed `ProblemDetails`
- **AND** `ApiException.Message` SHALL use `ProblemDetails.Detail` over `ProblemDetails.Title`

#### Scenario: No more InvalidOperationException for HTTP errors
- **WHEN** the API returns any non-2xx status code
- **THEN** `InvalidOperationException` SHALL NOT be thrown by `ApiClient`

### Requirement: 401 triggers silent refresh + retry (authenticated methods only)
When `ApiClient` receives a `401 Unauthorized` on an authenticated request, it SHALL attempt to refresh the token before failing.

#### Scenario: 401 on authenticated request triggers refresh
- **WHEN** the API returns `401` for a request with Bearer token
- **THEN** `ApiClient` SHALL call `/api/auth/refresh` with the stored refresh token
- **AND** if refresh succeeds, the original request SHALL be retried with the new access token
- **AND** the original caller SHALL receive the retry result (not the 401)

#### Scenario: 401 on refresh also fails → logout + redirect
- **WHEN** the API returns `401` for the refresh call
- **THEN** `AuthState.Logout()` SHALL be called
- **AND** the user SHALL be redirected to `/login`
- **AND** an `ApiException` SHALL NOT be thrown to the original caller (redirect takes precedence)

#### Scenario: 401 on retry after successful refresh → logout + redirect
- **WHEN** the refresh succeeds and the retried request returns `401` again
- **THEN** `AuthState.Logout()` SHALL be called
- **AND** the user SHALL be redirected to `/login`
- **AND** an `ApiException` SHALL NOT be thrown to the original caller (redirect takes precedence)

#### Scenario: 401 on public methods NOT intercepted
- **WHEN** a `Public*` method receives `401`
- **THEN** `ApiClient` SHALL NOT attempt refresh
- **AND** `ApiException` SHALL be thrown with status 401

#### Scenario: Concurrent 401s queue refresh
- **WHEN** multiple authenticated requests receive 401 simultaneously
- **THEN** only one refresh call SHALL be made
- **AND** all other requests SHALL wait and retry with the new token

### Requirement: ApiClient exposes no more InvalidOperationException
All `catch (InvalidOperationException)` blocks that depend on `ApiClient` SHALL be updated to catch `ApiException` or use generic `Exception` catching.

#### Scenario: Consumers updated
- **WHEN** a consumer catches `InvalidOperationException` from `ApiClient`
- **THEN** it SHALL be updated to catch `ApiException` instead

### Verification checklist

- [ ] ApiClient throws ApiException — scenarios below stay green
- [ ] 401 triggers silent refresh + retry (authenticated methods only) — scenarios below stay green
- [ ] ApiClient exposes no more InvalidOperationException — scenarios below stay green

