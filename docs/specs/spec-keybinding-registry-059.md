---
spec_id: keybinding-registry-059
title: Keybinding Registry
status: implemented
created: 2026-09-16
---

# Spec: Keybinding Registry (keybinding-registry-059)

## Purpose

POS components each used to own global key listeners, producing conflicting `@onkeydown` handlers and races over Escape. This capability defines one centralized keyboard shortcut registry (`KeyboardShortcutService` + `CommandRegistry`) where components register prioritized keybindings with an optional can-execute predicate, receive a disposable handle for cleanup, and are dispatched in a deterministic order. Invariant: the registry is the single arbiter of every POS-global key `keyboard.js` forwards (Escape, arrows, Delete, Ctrl+Shift+digits); legacy per-key .NET events remain only as the fallback for a keypress no registry handler consumes. Component-side lifecycle duties (dispose handles, no inline Escape-only `@onkeydown`) are owned by `keyboard-navigation-060`; keyboard focus/click behavior inside `keyboard.js` is specified here.

## Synopsis

`IKeyboardShortcutService.RegisterAsync(binding, handler, priority, canExecute)` SHALL store the binding in the `CommandRegistry` and return an `IAsyncDisposable` whose disposal removes exactly that binding (double disposal is a no-op). Every key `keyboard.js` forwards to the service (`OnEscape`, `OnArrowUp`, `OnArrowDown`, `OnDelete`, `OnCtrlNumber`) SHALL be dispatched through the `CommandRegistry` using a synthetic `KeyboardEventArgs`: handlers are evaluated highest-priority first and, within equal priority, in registration order (FIFO), and the first handler whose `CanExecute()` returns true is executed. `Delete` and `Backspace` both map to the `Delete` binding. `OnCtrlNumber` synthesizes the digit string as the key with Ctrl+Shift modifiers (keyboard.js resolves the digit from `e.code` because Shift modifies `e.key`). When no handler is registered, or none can execute, the corresponding legacy per-key event (`Escape`, `ArrowUp`, `ArrowDown`, `Delete`, `CtrlNumber`) SHALL fire for existing subscribers. Dispatch SHALL observe handler faults: a `CanExecute` predicate that throws is treated as not executable and dispatch continues with the next candidate; a handler that throws is logged at warning level and the keypress still counts as consumed — lower-priority handlers and the legacy per-key event never fire for that same keypress. `keyboard.js` SHALL attach its listener in the non-capture phase so Blazor `@onkeydown` handlers still fire, and SHALL NOT block Escape in editable inputs. Failures to start or stop the JS listener SHALL be logged at warning level without throwing.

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

### Requirement: All forwarded keys route through the registry
The `[JSInvokable]` entry points the JS listener calls (`OnEscape`, `OnArrowUp`, `OnArrowDown`, `OnDelete`, `OnCtrlNumber`) SHALL dispatch a synthetic `KeyboardEventArgs` through the registry before falling back to the corresponding legacy event. `Delete` and `Backspace` map to the same `Delete` binding; `OnCtrlNumber(n)` synthesizes key = digit string with Ctrl+Shift modifiers.

#### Scenario: Arrow key runs the registered handler
- **WHEN** `OnArrowUp` fires and a handler is registered for the `ArrowUp` binding
- **THEN** that handler executes and the legacy `ArrowUp` event does not fire

#### Scenario: Ctrl+Shift+digit reaches its registered binding
- **WHEN** `OnCtrlNumber(3)` fires and a handler is registered for `Ctrl+Shift+3`
- **THEN** that handler executes with synthetic args (key "3", Ctrl+Shift modifiers)

#### Scenario: Unconsumed key still fires the legacy event
- **WHEN** `OnDelete` fires and no `Delete` handler is registered (or none can execute)
- **THEN** the legacy `Delete` event fires as before

> **Deliberately not in the registry:** input-context keys stay as local
> `@onkeydown` handlers — Enter-to-confirm (shift modals, inventory modals),
> QuantityStepper arrow increment/decrement, and the POS product search's
> arrow/Enter/Escape result navigation (one cohesive input-local handler whose
> Escape branch must fire only while focus is in the search box, something a
> global binding cannot express). Surfaces outside the listener's lifecycle
> also stay off-registry: `keyboard.js` starts only under `PosLayout`, so
> `ModalSheet` (document-level Escape via `modalDialog.js`), the inventory
> modals and storefront/marketplace pages cannot reach registry dispatch —
> extending the listener lifecycle beyond `PosLayout` is a tracked follow-up,
> not part of this capability.

### Requirement: Dispatch observes and isolates handler faults
`CommandRegistry.DispatchAsync` SHALL await the winning handler and observe its faults. A handler that throws SHALL be logged at warning level (exception attached, structured template) without propagating, and the keypress SHALL remain consumed: dispatch SHALL NOT cascade to lower-priority handlers and the legacy per-key event SHALL NOT fire for that keypress. A `CanExecute` predicate that throws SHALL be treated as "not executable" (logged at warning level) and dispatch SHALL continue with the next candidate. Logging stays at the dispatch boundary (warning) because user-initiated handlers already record their own recoverable failures at error level.

#### Scenario: Faulting handler is logged and does not propagate
- **WHEN** the highest-priority executable handler throws during execution
- **THEN** `DispatchAsync` completes without throwing and the exception is logged at warning level

#### Scenario: Faulting handler consumes the key
- **WHEN** the winning handler throws
- **THEN** lower-priority handlers are not executed and the legacy per-key event does not fire for that keypress

#### Scenario: Faulting canExecute predicate is skipped
- **WHEN** a handler's `CanExecute()` throws
- **THEN** the exception is logged at warning level and the next candidate handler is evaluated

### Requirement: Legacy events coexist with the registry
The `RegisterAsync` API SHALL coexist with the legacy per-key events (`Escape`, `ArrowUp`, `ArrowDown`, `Delete`, `CtrlNumber`) without breaking existing subscribers.

#### Scenario: Legacy events fire after registry dispatch
- **WHEN** an Escape event arrives and a prioritized handler is registered and consumes it
- **THEN** legacy `Escape` subscribers are not notified for that event

#### Scenario: Legacy-only keys keep working
- **WHEN** Ctrl+number, arrow, or delete keys are pressed and no registry handler consumes them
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
- [ ] Dispatch observes and isolates handler faults — scenarios below stay green
- [ ] All forwarded keys route through the registry — scenarios below stay green
- [ ] Legacy events coexist with the registry — scenarios below stay green
- [ ] Keyboard JS listener is non-capture and Escape-friendly — scenarios below stay green
