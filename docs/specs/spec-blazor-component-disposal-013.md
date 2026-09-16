---
spec_id: blazor-component-disposal-013
title: Blazor Component Disposal
status: implemented
created: 2026-09-16
---

# Spec: Blazor Component Disposal (blazor-component-disposal-013)

## Purpose

# blazor-component-disposal Specification

Ensures Blazor components that subscribe to state container events release those subscriptions when removed from the UI, so discarded components stop reacting to state changes and become collectable by the garbage collector.

## Design

Migrated verbatim from `openspec/specs/blazor-component-disposal/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`blazor-component-disposal` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

