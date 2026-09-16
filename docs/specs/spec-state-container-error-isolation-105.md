---
spec_id: state-container-error-isolation-105
title: State Container Error Isolation
status: implemented
created: 2026-09-16
---

# Spec: State Container Error Isolation (state-container-error-isolation-105)

## Purpose

State containers fan `OnChange` notifications out to an unknown number of subscriber components; without isolation, one subscriber that throws during a notification breaks the state mutation that triggered it and every later subscriber. This capability guarantees per-subscriber error isolation in the state containers so a faulty UI component cannot corrupt cart mutations. Scope: containers derived from `CartStateBase` (`PosCartState`, `StorefrontCartState`), which centralize the notification path. Component-side subscription lifecycle is owned by `blazor-component-disposal-013`.

## Synopsis

When a `CartStateBase`-derived container fires `OnChange`, the invocation SHALL be wrapped so an exception thrown by any subscriber is caught, logged at Debug level, and not propagated to the code that mutated the state; the container SHALL remain operational and later notifications SHALL still be delivered. A second subscriber throwing SHALL NOT prevent other subscribers earlier in the invocation list from having been notified. See the known-gap note below for containers that do not yet isolate.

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
- **WHEN** a subscriber's handler throws during `OnChange` invocation of a `CartStateBase`-derived container
- **THEN** the exception is logged via the container's injected `ILogger` at Debug level with a message identifying the event ("Cart state OnChange subscriber threw") and the exception details

> **Known gap (recorded per ADR-0001, rule 3):** only the `CartStateBase`-derived
> cart containers isolate `OnChange` today. `AuthState`, `CustomerSessionState`,
> and `ToastService` invoke `OnChange?.Invoke()` directly, so a throwing
> subscriber propagates the exception into the caller there. Candidate follow-up:
> extract the guarded-notification helper and apply it to those containers.

### Verification checklist

- [ ] Faulty subscriber does not prevent other subscribers from being notified — scenarios below stay green
- [ ] Exception is logged for diagnostics — scenarios below stay green

