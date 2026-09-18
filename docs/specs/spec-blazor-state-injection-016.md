---
spec_id: blazor-state-injection-016
title: Blazor State Injection
status: implemented
created: 2026-09-16
---

# Spec: Blazor State Injection (blazor-state-injection-016)

## Purpose

Establishes a single consumption pattern for Blazor state container services: they are obtained through dependency injection only, never passed between components as parameters. This keeps components decoupled from instance plumbing and testable via the service provider. Scope: state container services (`ICartState`, `IAuthState`, `ICustomerSessionState`, `IStorefrontCartState`, and future state containers). Invariant: a state container instance is resolved from the DI scope, never threaded through the component tree by hand. Subscriber-exception isolation on the containers' `OnChange` events is owned by `state-container-error-isolation-105`.

## Synopsis

Blazor components SHALL obtain state container services exclusively through dependency injection (`@inject` directive or `[Inject]` attribute) and SHALL NOT declare a state container as a `[Parameter]` or pass one to a child component as a parameter value. Because the containers are DI-scoped, all components in a circuit that inject the same state interface SHALL observe the same instance and the same change notifications. The checkout page's Cart and CheckoutPanel children SHALL each inject `ICartState` themselves. WHEN a state container interface is not registered in DI, component rendering SHALL throw Blazor's "cannot provide a value for property" exception at first render rather than silently operating without the container. Page behavior (cart display, quantity updates, item removal, payment, receipt preview) SHALL be identical to the pre-refactor behavior.

## Acceptance criteria

### Requirement: State services are consumed via dependency injection only
Blazor components SHALL obtain state container services (`ICartState`, `IAuthState`, and any future state container) exclusively through dependency injection (`@inject` directive or `[Inject]` attribute). No component SHALL declare a state container service as a component parameter (`[Parameter]`), and no component SHALL pass a state service instance to a child component as a parameter value.

#### Scenario: Checkout children inject the cart state
- **WHEN** the Cart and CheckoutPanel components render within the checkout page
- **THEN** each obtains `ICartState` via its own injection
- **AND** no parent passes a state service to them as a parameter

#### Scenario: No parameter-declared state services exist
- **WHEN** the Blazor project source is inspected
- **THEN** no `[Parameter]` property exists whose type is a state container interface

#### Scenario: Existing behavior is preserved after unification
- **WHEN** a cashier uses the checkout page after the refactor
- **THEN** cart display, quantity updates, item removal, payment, and receipt preview behave identically to before

### Verification checklist

- [ ] State services are consumed via dependency injection only — scenarios below stay green

