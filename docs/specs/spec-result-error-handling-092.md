---
spec_id: result-error-handling-092
title: Result Error Handling
status: implemented
created: 2026-09-16
---

# Spec: Result Error Handling (result-error-handling-092)

## Purpose

Errors that are part of normal operation (validation failures, not-found, concurrency conflicts, uniqueness violations) must not masquerade as exceptional control flow, and error classification must never depend on human-readable message text — rewording a message must never change system behavior. This spec owns the error-classification contract: expected failures travel as explicit result values (the `ErrorOr` result type: `ErrorType.Conflict`/`NotFound`/`Validation` plus optional machine-readable `Code` and `Metadata`), exceptions stay reserved for truly exceptional circumstances, and every consumer classifies via structured signals. Layer-specific mappings live with their owners: HTTP mapping in `controller-error-handling-038`, client-side branching in `api-client-error-handling-001`.

## Synopsis

Application-layer services with expected failure modes return explicit error results instead of throwing, and the result type forces callers to distinguish success from failure before accessing the value. No code under `src/` classifies errors by inspecting `ex.Message`, response body text, or any human-readable string: HTTP mapping uses the result's structured error type (`Conflict` → 409, `NotFound` → 404, `Validation` → 400), client-side branching uses the status code on `ApiException`, and unique-violation detection uses the PostgreSQL SQLSTATE constant. Cart upsert concurrency conflicts surface as HTTP 409 derived from a structured Conflict result, and a coded `insufficient-stock` validation error carries `productId`/`availableQuantity`/`requestedQuantity` metadata through to the ProblemDetails extensions.

## Acceptance criteria

### Requirement: Expected failures SHALL be returned as Result values
Application-layer services with expected failure modes (validation errors, not-found, concurrency conflicts, uniqueness violations) SHALL communicate failures by returning an explicit error result (the `ErrorOr` result abstraction) instead of throwing domain exceptions. Exceptions SHALL remain reserved for truly exceptional circumstances (infrastructure failures, programming errors).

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

> **Known deviation (gap, pending fix):** `WebhookEventProcessor.IsTransient`
> (`src/api/ArggonStores.Application/Orders/WebhookEventProcessor.cs`) currently
> classifies a `DomainValidationException` as retryable by calling
> `ex.Message.Contains("Insufficient stock")`. This violates the requirement above;
> the real, shipped behavior is that webhook retry classification depends on message
> text until a typed signal replaces it.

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

- [ ] Expected failures SHALL be returned as Result values — audit failing service paths return `ErrorOr` errors; no domain exceptions for expected modes
- [ ] Error classification SHALL NOT depend on message text — grep `src/` for `ex.Message.Contains`/`==` control flow (WebhookEventProcessor deviation above is the tracked exception)
- [ ] Cart conflict SHALL map to HTTP 409 without text matching — race two upserts; assert one 2xx and one 409; reword the message and re-assert
- [ ] Unique-violation detection SHALL use database error codes — duplicate a cash shift open; assert SQLSTATE-based classification
- [ ] Blazor error branching SHALL use HTTP status codes — simulate a 404 cart sync; assert status-code-driven clear-and-retry

*Migrated from `openspec/specs/result-error-handling/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
