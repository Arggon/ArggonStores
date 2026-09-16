---
spec_id: api-exception-003
title: API Exception
status: implemented
created: 2026-09-16
---

# Spec: API Exception (api-exception-003)

## Purpose

# API Exception

Defines the `ApiException` type, which preserves the server's `StatusCode`, `ResponseBody`, and `ProblemDetails` (RFC 7807) and replaces the removed `ApiError` type.

## Design

Migrated verbatim from `openspec/specs/api-exception/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`api-exception` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: ApiException preserves StatusCode
`ApiException` SHALL expose the HTTP status code that caused the exception.

#### Scenario: ApiException created with status code
- **WHEN** an `ApiException` is thrown from `ApiClient`
- **THEN** `ApiException.StatusCode` SHALL equal the HTTP status code of the response

#### Scenario: ApiException preserves ResponseBody
- **WHEN** the HTTP response has a body
- **THEN** `ApiException.ResponseBody` SHALL contain the raw JSON string of the response body

#### Scenario: ApiException with ProblemDetails
- **WHEN** the response body contains a JSON object with `type`, `title`, `status`, `detail`, or `errors` fields (RFC 7807)
- **THEN** `ApiException.TryGetProblemDetails()` SHALL return the parsed `ProblemDetails`
- **AND** `ApiException.Message` SHALL default to `ProblemDetails.Detail` if present, otherwise fall back to `ProblemDetails.Title` or the `ReasonPhrase`

### Requirement: ApiException replaces ApiError
The existing `ApiError` class SHALL be removed and replaced by `ApiException`.

#### Scenario: ApiError is removed
- **WHEN** the codebase is searched for `class ApiError`
- **THEN** it SHALL NOT exist
- **AND** all references to `ApiError` SHALL be updated to `ApiException`

### Requirement: ApiException supports implicit conversion for backward compat
`ApiException` SHALL be assignable to `Exception` (inherits from it naturally).

#### Scenario: Generic catch blocks still work
- **WHEN** code uses `catch (Exception)` after calling `ApiClient`
- **THEN** `ApiException` SHALL be caught by that block

### Verification checklist

- [ ] ApiException preserves StatusCode — scenarios below stay green
- [ ] ApiException replaces ApiError — scenarios below stay green
- [ ] ApiException supports implicit conversion for backward compat — scenarios below stay green

