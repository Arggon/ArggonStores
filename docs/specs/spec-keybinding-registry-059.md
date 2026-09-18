---
spec_id: keybinding-registry-059
title: Keybinding Registry
status: implemented
created: 2026-09-16
---

# Spec: Keybinding Registry (keybinding-registry-059)

## Purpose

POS components each used to own global key listeners, producing conflicting `@onkeydown` handlers and races over Escape. This capability defines one centralized keyboard shortcut registry (`KeyboardShortcutService` + `CommandRegistry`) where components register prioritized keybindings with an optional can-execute predicate, receive a disposable handle for cleanup, and are dispatched in a deterministic order. Invariant: the registry is the single arbiter of Escape; legacy per-key .NET events remain only as a fallback for keys not yet migrated. Component-side lifecycle duties (dispose handles, no inline Escape-only `@onkeydown`) are owned by `keyboard-navigation-060`; keyboard focus/click behavior inside `keyboard.js` is specified here.

## Synopsis

`IKeyboardShortcutService.RegisterAsync(binding, handler, priority, canExecute)` SHALL store the binding in the `CommandRegistry` and return an `IAsyncDisposable` whose disposal removes exactly that binding (double disposal is a no-op). Escape SHALL be the key routed through the registry: handlers are evaluated highest-priority first and, within equal priority, in registration order (FIFO), and the first handler whose `CanExecute()` returns true is executed; if none can execute, the legacy `Escape` event fires, and for keys without registry bindings the service SHALL fall back to its legacy events (arrows, delete, Ctrl+number). `keyboard.js` SHALL attach its listener in the non-capture phase so Blazor `@onkeydown` handlers still fire, and SHALL NOT block Escape in editable inputs. Failures to start or stop the JS listener SHALL be logged at warning level without throwing.

## Acceptance criteria

### Requirement: RegisterAsync returns a disposable handle
`IKeyboardShortcutService` SHALL provide `RegisterAsync` that accepts a key binding, a handler callback, a priority, and an optional can-execute predicate, and returns a disposable registration handle.

#### Scenario: RegisterAsync returns a disposable handle
- **WHEN** a component registers a binding via `RegisterAsync`
- **THEN** an `IAsyncDisposable` handle is returned
- **AND** disposing the handle unregisters the binding

#### Scenario: Duplicate unregistration is a no-op
- **WHEN** a component disposes its `IAsyncDisposable` handle twice
- **THEN** the second call is a no-op

#### Scenario: Unregister removes only the matching handler
- **WHEN** a handler is disposed
- **THEN** only that specific handler is removed, leaving other handlers for the same key intact

### Requirement: Multiple handlers per key combination resolve by priority then FIFO
The registry SHALL support multiple handlers for the same key combination, evaluated highest-priority first and, at equal priority, in registration order.

#### Scenario: Higher priority wins
- **WHEN** handlers exist at priority 100 and priority 50 for the same key
- **THEN** the priority 100 handler is evaluated first, regardless of registration order

#### Scenario: Handler order for same priority
- **WHEN** two handlers are registered with the same priority for the same key
- **THEN** they are evaluated in registration order (FIFO)

#### Scenario: Same priority handlers coexist
- **WHEN** two components register an Escape handler with priority 100
- **THEN** both handlers are stored and evaluated when Escape is pressed (the first with `CanExecute()=true` wins)

### Requirement: Dispatch executes the first executable handler
When a key event bound in the registry arrives, the service SHALL evaluate registered handlers in priority order and execute the first handler whose `CanExecute()` returns true.

#### Scenario: Highest priority executable handler wins
- **WHEN** an Escape event arrives with multiple handlers registered
- **THEN** handlers are evaluated in priority order (highest first)
- **AND** the first handler whose `CanExecute()` returns true is executed

#### Scenario: No handler can execute falls back to legacy event
- **WHEN** an Escape event arrives and no handler's `CanExecute()` returns true
- **THEN** the registry consumes nothing and the legacy `Escape` event fires for existing subscribers

> **Known gap (recorded per ADR-0001, rule 3):** only Escape is dispatched through
> the registry today — arrows, Delete, and Ctrl+number go straight to legacy .NET
> events (`OnArrowUp`, `OnDelete`, `OnCtrlNumber`). Also, `CommandRegistry.
> DispatchAsync` executes the winning handler fire-and-forget (`_ = ExecuteAsync`),
> so an exception thrown by a registered handler is never observed or logged.
> Candidate follow-ups: route the remaining keys through the registry; observe and
> log dispatch handler exceptions.

### Requirement: Legacy events coexist with the registry
The `RegisterAsync` API SHALL coexist with the legacy per-key events (`Escape`, `ArrowUp`, `ArrowDown`, `Delete`, `CtrlNumber`) without breaking existing subscribers.

#### Scenario: Legacy events fire after registry dispatch
- **WHEN** an Escape event arrives and a prioritized handler is registered and consumes it
- **THEN** legacy `Escape` subscribers are not notified for that event

#### Scenario: Legacy-only keys keep working
- **WHEN** Ctrl+number, arrow, or delete keys are pressed
- **THEN** the corresponding legacy event fires as before

### Requirement: Keyboard JS listener is non-capture and Escape-friendly
`keyboard.js` SHALL attach its keydown listener with `{capture: false}` and SHALL NOT block Escape in editable inputs. `barcode.js` keeps its own `{capture: true}` listener and is out of scope for this spec.

#### Scenario: barcode.js capture mode unchanged
- **WHEN** inspecting `barcode.js`
- **THEN** its listener remains registered with `{capture: true}`

#### Scenario: Listener startup failure is non-fatal
- **WHEN** importing `keyboard.js` or starting the listener fails (e.g., JS interop unavailable)
- **THEN** the service logs the exception at warning level and does not throw

### Verification checklist

- [ ] RegisterAsync returns a disposable handle — scenarios below stay green
- [ ] Multiple handlers per key combination resolve by priority then FIFO — scenarios below stay green
- [ ] Dispatch executes the first executable handler — scenarios below stay green
- [ ] Legacy events coexist with the registry — scenarios below stay green
- [ ] Keyboard JS listener is non-capture and Escape-friendly — scenarios below stay green
