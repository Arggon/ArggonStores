---
spec_id: keybinding-registry-059
title: Keybinding Registry
status: implemented
created: 2026-09-16
---

# Spec: Keybinding Registry (keybinding-registry-059)

## Purpose

Define a centralized keyboard shortcut registry system that allows components to register, prioritize, and clean up keybindings through a single service, eliminating scattered `@onkeydown` handlers and conflicting global listeners.

## Design

Migrated verbatim from `openspec/specs/keybinding-registry/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`keybinding-registry` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Registration
The `IKeyboardShortcutService` SHALL provide a `RegisterAsync` method that accepts a key binding, handler callback, priority, and optional can-execute predicate.

#### Scenario: RegisterAsync returns a disposable handle
- **WHEN** a component registers a binding via `RegisterAsync`
- **THEN** an `IAsyncDisposable` handle is returned
- **AND** disposing the handle unregisters the binding

#### Scenario: Multiple bindings for the same key resolved by priority
- **WHEN** multiple bindings are registered for the same key combination
- **THEN** all bindings SHALL be allowed
- **AND** they SHALL be resolved by priority

### Requirement: Multiple handlers per key combination supported
The command registry SHALL support multiple handlers for the same key combination at the same priority level, evaluated in registration order.

#### Scenario: Same priority handlers coexist
- **WHEN** two components register an Escape handler with priority 100
- **THEN** both handlers SHALL be stored and evaluated when Escape is pressed (the first with `CanExecute()=true` wins)

#### Scenario: Handler order for same priority
- **WHEN** two handlers are registered with the same priority for the same key
- **THEN** handlers SHALL be evaluated in registration order (FIFO)

#### Scenario: Higher priority still wins
- **WHEN** handlers exist at priority 100 and priority 50 for the same key
- **THEN** the priority 100 handler SHALL be evaluated first, regardless of registration order

#### Scenario: Unregister removes only the matching handler
- **WHEN** a handler is disposed
- **THEN** only that specific handler SHALL be removed, leaving other handlers at the same priority intact

### Dispatch
When a key event arrives, the service SHALL evaluate registered handlers in priority order (highest first) and execute the first handler whose `CanExecute()` returns `true`.

#### Scenario: Highest priority executable handler wins
- **WHEN** a key event arrives with multiple handlers registered
- **THEN** handlers are evaluated in priority order (highest first)
- **AND** the first handler whose `CanExecute()` returns `true` is executed

#### Scenario: No handler can execute
- **WHEN** a key event arrives and no handler's `CanExecute()` returns `true`
- **THEN** the event is ignored

### Coexistence
The new `RegisterAsync` API SHALL coexist with the existing `event EventHandler? Escape` etc. without breaking existing subscribers.

#### Scenario: Legacy events fire after registry dispatch
- **WHEN** a key event arrives and a prioritized handler is registered
- **THEN** legacy events fire AFTER the new registry dispatch
- **AND** the prioritized handler can consume the event first

#### Scenario: Both mechanisms work during migration
- **WHEN** both legacy events and registry bindings are in use
- **THEN** both mechanisms SHALL work
- **AND** the registry takes priority

### Component Lifecycle
Components MUST dispose their `IAsyncDisposable` handle in `Dispose`/`DisposeAsync`.

#### Scenario: Duplicate unregistration is a no-op
- **WHEN** a component disposes its `IAsyncDisposable` handle twice
- **THEN** the second call is a no-op

### Keyboard JS Listener
`keyboard.js` SHALL use `{capture: false}` (non-capture phase) and SHALL NOT block Escape in editable inputs.

#### Scenario: barcode.js capture mode unchanged
- **WHEN** inspecting `barcode.js`
- **THEN** it SHALL remain in `{capture: true}`
- **AND** it SHALL NOT be modified

### Verification checklist

- [ ] Multiple handlers per key combination supported — scenarios below stay green

