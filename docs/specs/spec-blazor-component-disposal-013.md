---
spec_id: blazor-component-disposal-013
title: Blazor Component Disposal
status: implemented
created: 2026-09-16
---

# Spec: Blazor Component Disposal (blazor-component-disposal-013)

## Purpose

Blazor components outlive their DOM presence: one that subscribes to a state container's `OnChange` and never unsubscribes keeps receiving notifications (stale re-render attempts) and pins the component in memory, since the event keeps a reference to it. This capability makes subscribe-in-init / unsubscribe-in-dispose a contract for every component reading state-container events, so discarded components go silent and become collectable. Invariant: exactly one unsubscribe per subscription. Failure isolation inside the notification path is owned by `state-container-error-isolation-105`.

## Synopsis

Any component that injects a state container (`ICartState` and equivalents) and reads it for rendering SHALL subscribe to its `OnChange` in `OnInitialized`/`OnInitializedAsync` and unsubscribe exactly once in `Dispose`/`DisposeAsync`; after removal, the component SHALL NOT re-render on further state changes. This applies to the cart surfaces (`Cart`, `CartItemsGrid`, `CheckoutPanel`, the Checkout page) and the cart-driven modals (`WeightEntryModal`, `UnitProductModal`). The unsubscribe-on-removal behavior SHALL be covered by component tests that dispose through the framework's disposal path and fail when a component omits its disposal declaration.

## Acceptance criteria

### Requirement: Components subscribe to and unsubscribe from state events
Any Blazor component that injects a state container service (such as `ICartState`) and reads its state for rendering SHALL subscribe to the container's `OnChange` event in `OnInitialized` or `OnInitializedAsync` and unsubscribe in `Dispose` or `DisposeAsync`, so the component re-renders when state changes externally and stops reacting after removal.

#### Scenario: Cart stops updating after being removed
- **GIVEN** the Cart component is displayed and subscribed to cart state changes
- **WHEN** the component is removed from the UI and the cart state changes afterwards
- **THEN** the removed component does not re-render in response to that change

#### Scenario: Checkout panel stops updating after being removed
- **GIVEN** the CheckoutPanel component is displayed and subscribed to cart state changes
- **WHEN** the component is removed from the UI and the cart state changes afterwards
- **THEN** the removed component does not re-render in response to that change

#### Scenario: Cart items grid stops updating after being removed
- **GIVEN** the CartItemsGrid component is displayed and subscribed to cart state changes
- **WHEN** the component is removed from the UI and the cart state changes afterwards
- **THEN** the removed component does not re-render in response to that change

#### Scenario: Checkout page subscribes to cart state changes
- **GIVEN** the Checkout page is displayed and injects `ICartState`
- **WHEN** the cart state changes while the page is active
- **THEN** the Checkout page re-renders in response to the change

#### Scenario: Modal components subscribe to cart state changes
- **GIVEN** a modal component (such as WeightEntryModal or UnitProductModal) is displayed and injects `ICartState` to compute derived values (e.g., available stock)
- **WHEN** the cart state changes while the modal is open
- **THEN** the modal re-renders with updated derived values

#### Scenario: All subscriptions are released on disposal
- **WHEN** a component that subscribed to `CartState.OnChange` is disposed by the framework
- **THEN** the subscription is removed exactly once, preventing memory leaks and stale callbacks

### Requirement: Disposal is exercised by automated tests
The unsubscribe-on-removal behavior SHALL be covered by component tests that dispose rendered components through the framework disposal path and verify each component releases its subscription exactly once.

#### Scenario: Subscription is released exactly once on disposal
- **WHEN** a component under test is rendered with a mocked cart state service and then disposed via the framework's component disposal
- **THEN** the unsubscribe operation on the state event is recorded exactly once

#### Scenario: Tests detect a missing disposal declaration
- **GIVEN** a component subscribes to a state event but does not declare itself disposable to the framework
- **WHEN** its unsubscribe-on-disposal test runs
- **THEN** the test fails, preventing regressions

### Verification checklist

- [ ] Components subscribe to and unsubscribe from state events — scenarios below stay green
- [ ] Disposal is exercised by automated tests — scenarios below stay green

