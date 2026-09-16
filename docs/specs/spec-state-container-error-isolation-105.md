---
spec_id: state-container-error-isolation-105
title: State Container Error Isolation
status: implemented
created: 2026-09-16
---

# Spec: State Container Error Isolation (state-container-error-isolation-105)

## Purpose

# state-container-error-isolation Specification

Guarantees that a single faulty event subscriber does not prevent other subscribers from being notified, isolating exceptions per-subscriber in all state containers.

## Design

Migrated verbatim from `openspec/specs/state-container-error-isolation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`state-container-error-isolation` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Faulty subscriber does not prevent other subscribers from being notified
When a state container fires its `OnChange` event, the invocation SHALL be wrapped in a try-catch so that an exception thrown by any subscriber is caught and logged without preventing the state container from continuing normal operation.

#### Scenario: Exception does not propagate to the state container
- **GIVEN** a state container fires its `OnChange` event and a subscriber's handler throws
- **WHEN** the event invocation completes
- **THEN** the exception is NOT propagated to the caller of `NotifyStateChanged()` and the state container remains in a valid operational state

### Requirement: Exception is logged for diagnostics
When a subscriber's handler throws an exception during `OnChange` invocation, the state container SHALL log the exception through the application `ILogger` infrastructure at Debug level without disrupting the application flow.

#### Scenario: Exception is written to debug output
- **WHEN** a subscriber's handler throws during `OnChange` invocation
- **THEN** the exception is logged via the state container's injected `ILogger` at Debug level with a message identifying the event and the exception details

### Verification checklist

- [ ] Faulty subscriber does not prevent other subscribers from being notified — scenarios below stay green
- [ ] Exception is logged for diagnostics — scenarios below stay green

