---
spec_id: result-error-handling-092
title: Result Error Handling
status: implemented
created: 2026-09-16
---

# Spec: Result Error Handling (result-error-handling-092)

## Purpose

# result-error-handling Specification

Expected failures are communicated through explicit Result values instead of exceptions, error classification never depends on exception message text, and HTTP/UI mappings derive from structured error types.

## Design

Migrated verbatim from `openspec/specs/result-error-handling/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`result-error-handling` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Expected failures SHALL be returned as Result values
Application-layer services with expected failure modes (validation errors, not-found, concurrency conflicts, uniqueness violations) SHALL communicate failures by returning an explicit error result instead of throwing domain exceptions. Exceptions SHALL remain reserved for truly exceptional circumstances (infrastructure failures, programming errors).

#### Scenario: Service reports a validation failure as a result
- **WHEN** a service operation encounters an expected validation failure
- **THEN** the operation returns a failed result carrying a structured validation error
- **AND** no exception is thrown for that failure

#### Scenario: Caller cannot ignore a failure result
- **WHEN** a caller receives the outcome of an operation that can fail
- **THEN** the outcome type requires the caller to distinguish success from failure before accessing the success value

### Requirement: Error classification SHALL NOT depend on message text
No code in `src/` SHALL inspect `ex.Message`, response body text, or any human-readable string to decide control flow, HTTP status codes, or UI behavior. Classification SHALL use structured signals: error types of the result abstraction, HTTP status codes on client exceptions, or database vendor error codes.

#### Scenario: Search for text-based matching finds nothing
- **WHEN** the source tree is searched for patterns like `ex.Message.Contains(...)` or `ex.Message == ...` used for control flow
- **THEN** no matches exist in `src/`

### Requirement: Cart conflict SHALL map to HTTP 409 without text matching
When a cart upsert fails due to optimistic-concurrency conflict detected at save time, the API SHALL respond with 409 Conflict and a descriptive retry message, derived from a structured Conflict error result — not from parsing exception messages.

#### Scenario: Concurrent cart upserts produce one success and one conflict
- **WHEN** two requests concurrently upsert the same cart
- **THEN** exactly one request succeeds
- **AND** the other request receives HTTP 409 with a message indicating the cart was modified by another operation

#### Scenario: Wording refactor does not change status mapping
- **WHEN** the descriptive conflict message text is reworded
- **THEN** the conflict still maps to HTTP 409 because mapping depends on the structured error type only

### Requirement: Unique-violation detection SHALL use database error codes
Detection of unique constraint violations SHALL compare the database vendor's structured error code (SQLSTATE) against its official constant, not substring matching over exception or server message text.

#### Scenario: Duplicate cash shift open is detected via SQLSTATE
- **WHEN** a save violates a unique constraint (SQLSTATE 23505)
- **THEN** the service classifies it as a uniqueness violation using the SQLSTATE code
- **AND** returns a structured Conflict/Validation error result for the caller to map to an appropriate user-facing response

### Requirement: Blazor error branching SHALL use HTTP status codes
Client-side handling of API errors SHALL branch on the structured status code carried by the API client exception, not on matching response message text.

#### Scenario: Storefront cart sync recovers from a stale cart
- **WHEN** the cart sync request fails because the cart no longer exists (HTTP 404)
- **THEN** the storefront clears the local cart state and retries the sync
- **AND** this decision is made from the exception's status code, not its message

### Verification checklist

- [ ] Expected failures SHALL be returned as Result values — scenarios below stay green
- [ ] Error classification SHALL NOT depend on message text — scenarios below stay green
- [ ] Cart conflict SHALL map to HTTP 409 without text matching — scenarios below stay green
- [ ] Unique-violation detection SHALL use database error codes — scenarios below stay green
- [ ] Blazor error branching SHALL use HTTP status codes — scenarios below stay green

