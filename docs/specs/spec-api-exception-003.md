---
spec_id: api-exception-003
title: API Exception
status: implemented
created: 2026-09-16
---

# Spec: API Exception (api-exception-003)

## Purpose

The Blazor API client needs a single exception type that carries everything a caller needs to react to a failed HTTP response — the status code, the raw body, and the parsed RFC 7807 ProblemDetails when the server sent one — so error handling branches on structured data instead of string matching. This spec owns that exception contract (`ApiException` in `src/blazor/ArggonStores.Web/Models/Common.cs`); the HTTP status-code branching built on top of it is owned by `result-error-handling-092`.

## Synopsis

`ApiClient` throws `ApiException` for any non-success API response, carrying the HTTP status code, the raw response body, and the `Retry-After` header value when present. `ApiException.TryGetProblemDetails()` parses the body as an RFC 7807 ProblemDetails when it contains `type`, `title`, or `detail`, and returns `false` for empty, malformed, or non-ProblemDetails bodies. The exception message resolves to the first available of ProblemDetails `detail`, `title`, the JSON `error` field, the body truncated at 300 characters, the caller-supplied fallback, or `"An error occurred"`. `ApiException` derives from `Exception`, so generic catch blocks keep working, and the retired `ApiError` type no longer exists.

## Acceptance criteria

### Requirement: ApiException preserves the failure's structured data
`ApiException` SHALL expose the HTTP status code that caused the exception, the raw response body, and the `Retry-After` header value when the server sent one.

#### Scenario: ApiException created from a non-success response
- **WHEN** `ApiClient` receives a non-success HTTP response
- **THEN** the thrown `ApiException.StatusCode` SHALL equal the HTTP status code of the response
- **AND** `ApiException.ResponseBody` SHALL contain the raw body string
- **AND** `ApiException.RetryAfter` SHALL carry the `Retry-After` header when present

#### Scenario: ApiException with ProblemDetails
- **WHEN** the response body contains a JSON object with a `type`, `title`, or `detail` field (RFC 7807)
- **THEN** `ApiException.TryGetProblemDetails()` SHALL return the parsed `ProblemDetails`
- **AND** ProblemDetails extension members (e.g. `code`, `productId`, `availableQuantity`) SHALL be available through the `Extensions` dictionary

### Requirement: ApiException message resolution is deterministic
`ApiException.Message` SHALL resolve to the first available value of: ProblemDetails `detail`, ProblemDetails `title`, the JSON `error` field, the response body truncated to 300 characters (plus an ellipsis), the caller-supplied fallback message, or `"An error occurred"`.

#### Scenario: Message falls back through the chain
- **WHEN** the response body has no parseable `detail`, `title`, or `error` string
- **THEN** the message SHALL be the body itself if it is at most 300 characters, or its first 300 characters plus an ellipsis

### Requirement: Malformed bodies degrade gracefully
A response body that is empty, is not valid JSON, or is JSON without ProblemDetails members SHALL NOT throw from the exception constructor or from `TryGetProblemDetails()`.

#### Scenario: Non-JSON body
- **WHEN** the response body is not valid JSON
- **THEN** `TryGetProblemDetails()` SHALL return `false` with a null `ProblemDetails`
- **AND** `Message` SHALL be the caller-supplied fallback or `"An error occurred"`

#### Scenario: Empty body
- **WHEN** the response has no body
- **THEN** `TryGetProblemDetails()` SHALL return `false`
- **AND** `Message` SHALL be the caller-supplied fallback (the HTTP reason phrase) or `"An error occurred"`

### Requirement: ApiException replaces ApiError and remains an Exception
The retired `ApiError` class SHALL NOT exist, and `ApiException` SHALL be catchable as `Exception`.

#### Scenario: Generic catch blocks still work
- **WHEN** code uses `catch (Exception)` after calling `ApiClient`
- **THEN** `ApiException` SHALL be caught by that block

### Verification checklist

- [ ] ApiException preserves the failure's structured data — throw on a non-success response; assert StatusCode, ResponseBody, RetryAfter, and ProblemDetails parsing including extensions
- [ ] ApiException message resolution is deterministic — assert the detail → title → error → truncated body → fallback → default chain
- [ ] Malformed bodies degrade gracefully — feed empty and non-JSON bodies; no throw, `TryGetProblemDetails()` returns false
- [ ] ApiException replaces ApiError and remains an Exception — no `class ApiError` in the codebase; catch-as-`Exception` succeeds

*Migrated from `openspec/specs/api-exception/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
