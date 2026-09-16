---
spec_id: api-client-error-handling-001
title: API Client Error Handling
status: implemented
created: 2026-09-16
---

# Spec: API Client Error Handling (api-client-error-handling-001)

## Purpose

# API Client Error Handling

Defines how `ApiClient` surfaces API failures: every HTTP method throws `ApiException` instead of `InvalidOperationException` on non-2xx responses. The 401 silent token refresh, retry, and logout/redirect behavior is owned by `spec-session-persistence-100` (Silent 401 handling) and is not restated here.

## Design

Migrated verbatim from `openspec/specs/api-client-error-handling/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`api-client-error-handling` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

> 401 handling (silent refresh + retry, logout/redirect on failed refresh, concurrent 401 queueing, `Public*` and raw-method interception rules): see `spec-session-persistence-100`.

### Requirement: ApiClient throws ApiException
All HTTP methods in `ApiClient` — including `GetRawAsync` and `PostRawAsync` — SHALL throw `ApiException` instead of `InvalidOperationException` when the response status code is not successful.

#### Scenario: Non-success status throws ApiException
- **WHEN** the API returns any non-2xx status code
- **THEN** `ApiClient` SHALL throw `ApiException` with the status code, response body, and message from the server

#### Scenario: Raw methods throw ApiException
- **WHEN** `GetRawAsync` or `PostRawAsync` receives any non-2xx status code
- **THEN** `ApiException` SHALL be thrown with the status code, response body, and `Retry-After` header (when present)
- **AND** `InvalidOperationException` SHALL NOT be thrown

#### Scenario: ProblemDetails preserved in ApiException
- **WHEN** the API returns a `ProblemDetails` JSON body (RFC 7807)
- **THEN** `ApiException.TryGetProblemDetails()` SHALL return the parsed `ProblemDetails`
- **AND** `ApiException.Message` SHALL use `ProblemDetails.Detail` over `ProblemDetails.Title`

#### Scenario: No more InvalidOperationException for HTTP errors
- **WHEN** the API returns any non-2xx status code
- **THEN** `InvalidOperationException` SHALL NOT be thrown by `ApiClient`

### Requirement: ApiClient exposes no more InvalidOperationException
All `catch (InvalidOperationException)` blocks that depend on `ApiClient` SHALL be updated to catch `ApiException` or use generic `Exception` catching.

#### Scenario: Consumers updated
- **WHEN** a consumer catches `InvalidOperationException` from `ApiClient`
- **THEN** it SHALL be updated to catch `ApiException` instead

### Verification checklist

- [ ] ApiClient throws ApiException — scenarios below stay green
- [ ] 401 handling — owned by spec-session-persistence-100 (cross-reference, not restated here)
- [ ] ApiClient exposes no more InvalidOperationException — scenarios below stay green

