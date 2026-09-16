---
spec_id: blazor-catch-block-logging-011
title: Blazor Catch Block Logging
status: implemented
created: 2026-09-16
---

# Spec: Blazor Catch Block Logging (blazor-catch-block-logging-011)

## Purpose

# Blazor Catch Block Logging Specification

Ensure the Blazor frontend is diagnosable in production: every error path either records
what failed through the standard logging abstraction or is an intentional, documented
exception swallow. Errors must never disappear silently, and framework console writes must
not bypass logging filters and telemetry.

## Design

Migrated verbatim from `openspec/specs/blazor-catch-block-logging/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`blazor-catch-block-logging` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Catch blocks log or document their intent
Every catch block in the Blazor frontend SHALL either record the error through `ILogger` (including the exception object) or contain a comment that documents why the exception is deliberately swallowed.

#### Scenario: Recoverable failure is logged as warning
- **WHEN** an operation that the app can recover from fails (e.g., a background cache refresh or a keyboard/interop handler)
- **THEN** the catch block logs the exception with a warning-level entry using structured message templates

#### Scenario: User-facing operation failure is logged as error
- **WHEN** an operation the user initiated fails (e.g., checkout, payment, receipt printing)
- **THEN** the catch block logs the exception with an error-level entry

#### Scenario: Deliberate swallow is documented
- **WHEN** an exception is caught and intentionally not logged (e.g., `JSDisconnectedException` during disposal, teardown races, documented fallbacks)
- **THEN** the catch block contains a comment referencing the reason, aligned with official Blazor guidance for `JSDisconnectedException`

### Requirement: Framework console writes are not used for error logging
Services and components in the Blazor frontend SHALL NOT use `Console.WriteLine`, `Console.Error.WriteLine`, or `Debug.WriteLine` to record errors; they SHALL use `ILogger<T>` obtained through dependency injection.

#### Scenario: Existing console-based error logging is converted
- **WHEN** a service or component currently records errors via `Console.WriteLine` or `Debug.WriteLine`
- **THEN** it logs through `ILogger<T>` instead, with no change to application behavior

### Requirement: Re-thrown exceptions preserve original details
When a catch block wraps and re-throws an exception, the original exception SHALL be preserved (e.g., as the inner exception) so diagnostic information is not lost.

#### Scenario: Receipt printing wraps a lower-level failure
- **WHEN** receipt printing fails at a lower level and the service re-throws a wrapped exception
- **THEN** the wrapped exception includes the original exception, and the failure is also logged

### Requirement: Silent background failures surface in logs
Background operations that fail while continuing to serve stale or degraded data (e.g., cache refresh, SignalR reconnection) SHALL log the failure so operators can detect degraded states.

#### Scenario: Query cache background refresh fails
- **WHEN** a background refresh of cached query data throws
- **THEN** the failure is logged with the exception, and the caller continues to receive the cached data as before

#### Scenario: Hub adapter refresh fails
- **WHEN** a refresh driven by the pending-orders hub adapter fails for a reason other than authentication
- **THEN** the failure is logged with the exception, and existing connection-state handling is unchanged

### Verification checklist

- [ ] Catch blocks log or document their intent — scenarios below stay green
- [ ] Framework console writes are not used for error logging — scenarios below stay green
- [ ] Re-thrown exceptions preserve original details — scenarios below stay green
- [ ] Silent background failures surface in logs — scenarios below stay green

