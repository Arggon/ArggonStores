---
spec_id: cart-persistence-error-observability-021
title: Cart Persistence Error Observability
status: implemented
created: 2026-09-16
---

# Spec: Cart Persistence Error Observability (cart-persistence-error-observability-021)

## Purpose

Guarantees that failures to load or save the client-side shopping cart from browser localStorage are observable: they are logged through the application logging infrastructure and surface in the browser developer console, so cart data loss is never silent for shoppers or developers. Scope: the client-side cart state services (`CartStateBase`, POS and Storefront carts) and the payment brick unmount path. Server-side persistence errors are owned by `cart-upsert-optimistic-concurrency-024`; webhook persistence errors by `payment-webhook-inbox-071`.

## Synopsis

When a cart state service cannot read or parse the persisted cart during initialization, it logs a warning with the exception details and continues with an empty cart; a missing (empty) storage value starts empty without a warning. When a storage write fails, the failure is logged as a warning and the in-memory cart stays usable for the session. Cart persistence tasks and the payment brick unmount call are never discarded without observing their outcome: deliberately tolerated teardown exceptions (such as a disconnected circuit during disposal) are caught explicitly, and any other failure is logged.

## Acceptance criteria

### Requirement: Cart initialization failure is logged
When a cart state service cannot read or parse the persisted cart from browser storage during initialization, the service SHALL log a warning with the exception details through `ILogger` and continue with an empty cart.

#### Scenario: Corrupted persisted cart starts empty with a logged warning
- **GIVEN** the browser storage contains a corrupted or unreadable cart value for the current store
- **WHEN** the storefront cart is initialized
- **THEN** a warning with the exception is written to the browser developer console
- **AND** the shopper sees an empty cart instead of an error screen

#### Scenario: Missing persisted cart does not log a warning
- **GIVEN** the browser storage contains no persisted cart for the current store
- **WHEN** the cart is initialized
- **THEN** the cart starts empty and no warning is logged

### Requirement: No silent JavaScript interop failures in cart and payment unmount paths
The cart state services and the payment brick unmount path SHALL NOT discard JavaScript interop tasks without observing their outcome. Deliberately tolerated exceptions (such as a disconnected circuit during disposal) SHALL be caught explicitly.

#### Scenario: Payment brick unmount failure is observed
- **GIVEN** the payment brick component is being disposed
- **WHEN** the JavaScript unmount call fails
- **THEN** the failure is caught and logged (or explicitly tolerated when the runtime is shutting down)
- **AND** the failure is not silently discarded

### Requirement: Persistence failures do not disrupt the shopper
When saving the cart to browser storage fails, the shopper's in-session cart SHALL remain usable and the failure SHALL be logged.

#### Scenario: Storage write failure keeps the cart usable
- **GIVEN** the shopper has items in the cart and browser storage rejects a write (for example, quota exceeded)
- **WHEN** the cart is persisted
- **THEN** the in-memory cart continues to work for the current session
- **AND** the failure is logged as a warning in the browser developer console

### Verification checklist

- [ ] Cart initialization failure is logged — scenarios below stay green
- [ ] No silent JavaScript interop failures in cart and payment unmount paths — scenarios below stay green
- [ ] Persistence failures do not disrupt the shopper — scenarios below stay green

