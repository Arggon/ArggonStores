---
spec_id: pos-error-boundary-074
title: POS Error Boundary
status: implemented
created: 2026-09-16
---

# Spec: POS Error Boundary (pos-error-boundary-074)

## Purpose

Keeps the POS usable when a page or component fails unexpectedly: layout-level error
boundaries contain unhandled faults so the POS shell survives, visitors get a
recoverable, design-token-compliant error view, and recoverable action failures
surface through the error toast instead of crashing the renderer. Invariant: a single
unhandled fault must never take down the whole WASM renderer, and every caught fault
must be observable in the application log.

*Migrated verbatim from `openspec/specs/pos-error-boundary/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); synopsis and error paths rewritten
per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

The POS layout wraps its page body (`@Body`) in a `LoggingErrorBoundary`, so any
unhandled rendering, lifecycle, or event-handler fault inside a POS page is contained:
the error view replaces only the page content while the header, sidebar, and
navigation stay rendered and interactive. The boundary logs every caught exception
through the application logger (not only the console), offers a "Reintentar" retry
action, and resets to its healthy state on navigation (`OnParametersSet` calls
`Recover()`). Failures the visitor can retry from the same context — payment or cart
operations on the Checkout page — surface as error-styled status messages instead of
reaching the boundary. Faults thrown from fire-and-forget `async void` keyboard
handlers (which a boundary cannot catch) are guarded and logged at the handler.

## Acceptance criteria

### Requirement: Unhandled page faults SHALL not fail the POS renderer
An unhandled exception thrown by any POS page or component rendered inside the POS layout (rendering, lifecycle, or event-handler faults, including faults routed through the component error path) SHALL be contained by an error boundary wrapping the POS page body. The POS layout shell (header, sidebar, navigation) SHALL remain rendered and interactive after such a fault. The error view SHALL use only design tokens from the Cart Arc design system (`Styles/app.css` `@theme` custom properties) with no hardcoded colors.

#### Scenario: Cart fault dispatched from Checkout
- **WHEN** a cart operation failure is dispatched from a Checkout confirmation handler (`DispatchExceptionAsync`)
- **THEN** the error boundary renders its error view in place of the page content
- **AND** the POS header and sidebar remain visible and interactive

#### Scenario: Render fault in a POS page
- **WHEN** a POS page throws during rendering or in a lifecycle method
- **THEN** the error boundary renders its error view instead of failing the whole renderer
- **AND** the layout shell remains visible

#### Scenario: Error view uses design tokens only
- **WHEN** the error boundary error view is rendered
- **THEN** it is styled exclusively with design tokens from `Styles/app.css` (for example `bg-error-container`/`text-error`) and contains no hardcoded color values

#### Scenario: Fault in an async void keyboard handler
- **WHEN** an exception escapes a keyboard-shortcut handler in the POS layout (async void handlers that an error boundary cannot observe)
- **THEN** the handler catches it and logs it through the application logger; the renderer does not crash and no error view is shown

### Requirement: Error boundary SHALL be recoverable
The POS error boundary SHALL offer the visitor a way to recover from the error state, and SHALL reset to its healthy state when the visitor navigates to a different page. Caught exceptions SHALL be logged through the application logger.

#### Scenario: Visitor retries after a fault
- **WHEN** the error boundary is showing its error view and the visitor activates the "Reintentar" action
- **THEN** the boundary resets to its healthy state and re-renders the page content

#### Scenario: Navigation resets the boundary
- **WHEN** the error boundary is in the error state and the visitor navigates to another POS page
- **THEN** the boundary resets (`Recover()` on parameters set) and the new page renders normally

#### Scenario: Caught exceptions are logged
- **WHEN** the error boundary catches an exception
- **THEN** the exception is logged via the application logger (not only the console)

### Requirement: Recoverable action failures SHALL surface through the error toast
Recoverable action failures on the POS Checkout page (payment failures, cart operation failures the visitor can retry from the same context) SHALL surface as error-styled toast messages consistent with the existing status message pattern. They SHALL NOT be rendered with success styling.

#### Scenario: Cart add failure shows an error toast
- **WHEN** a cart add from a Checkout confirmation handler fails and the failure is handled as a recoverable error
- **THEN** the toast renders with the error styling (`bg-error-container`), not the success styling

#### Scenario: Payment failure keeps its existing surface
- **WHEN** a card payment or cash sale fails on Checkout
- **THEN** the visitor sees the failure via the error-styled toast while staying on the page (per `pos-checkout-payment-073`)

### Requirement: The weight confirmation flow SHALL be covered by page-level tests
The Checkout weight confirmation flow (`WeightEntryModal.OnConfirm` → `ConfirmWeight` → awaited `AddItem`) SHALL have page-level tests symmetric to the unit confirmation flow: a happy path asserting the awaited `AddItem` call and modal closure, and a fault path asserting the user-visible error surface and that the modal is not closed.

#### Scenario: Weight confirmation happy path
- **WHEN** the visitor confirms a weight in the weight entry modal
- **THEN** `AddItem` is awaited exactly once with the entered weight and the modal closes

#### Scenario: Weight confirmation fault surfaces to the visitor
- **WHEN** the cart add fails while confirming a weight
- **THEN** the exception is re-dispatched through `DispatchExceptionAsync` to the error path and the weight modal is not closed

### Verification checklist

- [ ] Unhandled page faults SHALL not fail the POS renderer — scenarios below stay green
- [ ] Error boundary SHALL be recoverable — scenarios below stay green
- [ ] Recoverable action failures SHALL surface through the error toast — scenarios below stay green
- [ ] The weight confirmation flow SHALL be covered by page-level tests — scenarios below stay green
