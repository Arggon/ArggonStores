---
spec_id: blazor-state-injection-016
title: Blazor State Injection
status: implemented
created: 2026-09-16
---

# Spec: Blazor State Injection (blazor-state-injection-016)

## Purpose

# blazor-state-injection Specification

Establishes a single consumption pattern for Blazor state container services: they are obtained through dependency injection only, never passed between components as parameters. This keeps components decoupled from instance plumbing and testable via the service provider.

## Design

Migrated verbatim from `openspec/specs/blazor-state-injection/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`blazor-state-injection` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

