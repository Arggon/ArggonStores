---
spec_id: api-client-error-handling-001
title: API Client Error Handling
status: implemented
created: 2026-09-16
---

# Spec: API Client Error Handling (api-client-error-handling-001)

## Purpose

The Blazor WASM client previously surfaced HTTP failures as `InvalidOperationException`, a .NET plumbing exception that callers could not distinguish from genuine programming bugs and that carried no status code or response body. This capability gives every API failure in `ApiClient` one typed surface — `ApiException` — carrying the status code, the raw response body, and the `Retry-After` header when present. Scope: transport-level error surfacing in `ApiClient` only. The 401 silent token refresh, retry, and logout/redirect behavior is owned by `spec-session-persistence-100` (Silent 401 handling) and is not restated here.

_Inherits the OpenSpec requirements migrated from `openspec/specs/api-client-error-handling/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

Every HTTP method of `ApiClient` — including `GetRawAsync` and `PostRawAsync` — SHALL throw `ApiException` when the response status code is not successful; `InvalidOperationException` SHALL never be thrown for an HTTP error response. The exception SHALL carry the status code, the raw response body, and the `Retry-After` response header when present. When the body is an RFC 7807 `ProblemDetails` document, `TryGetProblemDetails()` SHALL return the parsed object and the exception message SHALL prefer `detail` over `title` (falling back to an `error` JSON property, then the HTTP reason phrase). `Public*` methods pass through the same `ApiException` contract. 401 interception (silent refresh, retry, logout/redirect) is out of scope here: see `spec-session-persistence-100`.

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

#### Scenario: Non-ProblemDetails body degrades gracefully
- **WHEN** the response body is empty, malformed JSON, or a JSON object without `type`/`title`/`detail` properties (e.g. `{ "error": "..." }`)
- **THEN** `TryGetProblemDetails()` SHALL return `false`
- **AND** `ApiException` SHALL still be thrown, with the message resolved from the `error` JSON property when present, falling back to the HTTP reason phrase

#### Scenario: No more InvalidOperationException for HTTP errors
- **WHEN** the API returns any non-2xx status code
- **THEN** `InvalidOperationException` SHALL NOT be thrown by `ApiClient`

### Requirement: ApiClient exposes no more InvalidOperationException
All `catch (InvalidOperationException)` blocks that depend on `ApiClient` SHALL be updated to catch `ApiException` or use generic `Exception` catching.

#### Scenario: Consumers updated
- **WHEN** a consumer catches `InvalidOperationException` from `ApiClient`
- **THEN** it SHALL be updated to catch `ApiException` instead

#### Scenario: Session-expired interruption is not an ApiException
- **WHEN** the silent-401 flow gives up (refresh failed or retry still 401) and redirects to `/login`
- **THEN** the request pipeline SHALL be terminated by an `OperationCanceledException` after the logout/redirect, per `spec-session-persistence-100`
- **AND** no `ApiException` SHALL be thrown for that request

### Verification checklist

- [ ] ApiClient throws ApiException — scenarios below stay green
- [ ] 401 handling — owned by spec-session-persistence-100 (cross-reference, not restated here)
- [ ] ApiClient exposes no more InvalidOperationException — scenarios below stay green
