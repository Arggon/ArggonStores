---
spec_id: state-container-error-isolation-105
title: State Container Error Isolation
status: implemented
created: 2026-09-16
---

# Spec: State Container Error Isolation (state-container-error-isolation-105)

## Purpose

State containers fan `OnChange` notifications out to an unknown number of subscriber components; without isolation, one subscriber that throws during a notification breaks the state mutation that triggered it and every later subscriber. This capability guarantees per-subscriber error isolation in the state containers so a faulty UI component cannot corrupt cart mutations. Scope: containers derived from `CartStateBase` (`PosCartState`, `StorefrontCartState`), which centralize the notification path, plus the other state containers (`AuthState`, `CustomerSessionState`, `ToastService`) that notify through the same shared `GuardedOnChange` helper. Component-side subscription lifecycle is owned by `blazor-component-disposal-013`.

## Synopsis

When a state container fires `OnChange`, each subscriber SHALL be invoked in isolation: an exception thrown by any subscriber SHALL be caught, logged at Debug level, and not propagated to the code that mutated the state; the container SHALL remain operational and subscribers later in the invocation list SHALL still be notified. Subsequent notifications SHALL still be delivered.

## Acceptance criteria

### Requirement: Faulty subscriber does not prevent other subscribers from being notified
When a state container fires its `OnChange` event, the invocation SHALL be wrapped in a try-catch so that an exception thrown by any subscriber is caught and logged without preventing the state container from continuing normal operation.

#### Scenario: Exception does not propagate to the state container
- **GIVEN** a state container fires its `OnChange` event and a subscriber's handler throws
- **WHEN** the event invocation completes
- **THEN** the exception is NOT propagated to the caller of `NotifyStateChanged()` and the state container remains in a valid operational state

#### Scenario: Subscribers after the faulty one are still notified
- **GIVEN** a state container whose `OnChange` invocation list holds an early subscriber that throws followed by another subscriber
- **WHEN** the state container notifies the event (e.g. a cart mutation, or `AuthState` raising `OnChange`/`OnRefreshNeeded`)
- **THEN** the subscriber after the faulty one HAS been notified

### Requirement: Exception is logged for diagnostics
When a subscriber's handler throws an exception during `OnChange` invocation, the state container SHALL log the exception through the application `ILogger` infrastructure at Debug level without disrupting the application flow.

#### Scenario: Exception is written to debug output
- **WHEN** a subscriber's handler throws during `OnChange` invocation of a `CartStateBase`-derived container
- **THEN** the exception is logged via the container's injected `ILogger` at Debug level with a message identifying the event ("Cart state OnChange subscriber threw") and the exception details

### Verification checklist

- [ ] Faulty subscriber does not prevent other subscribers from being notified — scenarios below stay green
- [ ] Exception is logged for diagnostics — scenarios below stay green

