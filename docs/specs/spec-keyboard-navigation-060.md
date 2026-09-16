---
spec_id: keyboard-navigation-060
title: Keyboard Navigation
status: implemented
created: 2026-09-16
---

# Spec: Keyboard Navigation (keyboard-navigation-060)

## Purpose

Define keyboard navigation and shortcut behavior for the POS system, including product shortcuts, cart navigation, and modal management.

## Design

Migrated verbatim from `openspec/specs/keyboard-navigation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`keyboard-navigation` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Keyboard shortcuts in a dedicated JS module
The keyboard shortcuts SHALL be moved from `PosLayout.razor` inline `eval()` to a dedicated `wwwroot/js/keyboard.js` module loaded via JS interop.

#### Scenario: Shortcuts initialized on first render
- **WHEN** `PosLayout.OnAfterRenderAsync(firstRender=true)` executes
- **THEN** `keyboard.js` SHALL be imported and `startListening(dotNetRef)` SHALL be called

#### Scenario: Shortcuts cleaned up on dispose
- **WHEN** `PosLayout.Dispose()` executes
- **THEN** `keyboard.js` `stopListening()` SHALL be called

### Requirement: Existing Ctrl shortcuts preserved
Ctrl+K (focus search), Ctrl+P (pay now), Ctrl+L (clear cart) SHALL continue working as before. These shortcuts SHALL be handled entirely in JavaScript without roundtripping through .NET.

#### Scenario: Ctrl+K focuses search
- **WHEN** user presses Ctrl+K (not in an input)
- **THEN** the search input `#pos-product-search` SHALL receive focus
- **AND** no .NET methods are invoked as part of this shortcut's handling

#### Scenario: Ctrl+P triggers pay
- **WHEN** user presses Ctrl+P
- **THEN** the `#pos-pay-now` button SHALL be clicked
- **AND** no .NET methods are invoked as part of this shortcut's handling

#### Scenario: Ctrl+L clears cart
- **WHEN** user presses Ctrl+L
- **THEN** the `#pos-clear-cart` button SHALL be clicked
- **AND** no .NET methods are invoked as part of this shortcut's handling

### Requirement: Arrow keys navigate cart items
The system SHALL support ↑↓ arrow keys to navigate and select items in the cart, with a visual highlight on the selected item.

#### Scenario: Arrow down selects next cart item
- **WHEN** user presses ↓ (not in an input, cart has items)
- **THEN** the next cart item SHALL be selected (highlighted)

#### Scenario: Arrow up selects previous cart item
- **WHEN** user presses ↑ and a cart item is selected
- **THEN** the previous cart item SHALL be selected

### Requirement: Delete key removes selected item
The system SHALL remove the currently selected cart item when Supr or Backspace is pressed.

#### Scenario: Delete removes selected item
- **WHEN** a cart item is selected and user presses Supr/Backspace
- **THEN** the item SHALL be removed from `CartState`

### Requirement: Ctrl+Shift+1..9 shortcuts to frequent products
The system SHALL support Ctrl+Shift+1 through Ctrl+Shift+9 as shortcuts to frequently sold products (Ctrl+number conflicts with browser tab switching).

#### Scenario: Ctrl+Shift+1 adds first frequent product
- **WHEN** user presses Ctrl+Shift+1
- **THEN** the first frequent product SHALL be added to cart

#### Scenario: No frequent products configured
- **WHEN** user presses Ctrl+Shift+1 and no frequent products are set
- **THEN** nothing happens (no error)

### Requirement: Escape closes modals and clears search
The Escape key SHALL close any open modal or clear the search field. All Escape handling SHALL go through `KeyboardShortcutService` as the single source of truth.

#### Scenario: Escape fires in editable inputs for modals
- **WHEN** focus is inside an input field within an open modal
- **THEN** pressing Esc SHALL still close the modal (Escape is NOT blocked in editable elements)

#### Scenario: Modals register their own Escape handler
- **WHEN** `WeightEntryModal`, `UnitProductModal`, or `CashPaymentModal` is open
- **THEN** the modal SHALL register an Escape handler via `RegisterAsync()` with priority 100
- **AND** the modal SHALL NOT have a `@onkeydown` handler just for Escape

#### Scenario: ProductFormModal uses KeyboardShortcutService
- **WHEN** `ProductFormModal` is open and user presses Esc
- **THEN** the modal SHALL close via `KeyboardShortcutService.RegisterAsync()`
- **AND** SHALL NOT use a legacy JS interop path (`window.hermesKanbanPfm`)

#### Scenario: Checkout closes inline modals
- **WHEN** `showCardPayment` or `showPaymentMethodModal` is shown and user presses Esc
- **THEN** the visible inline modal SHALL close via `RegisterAsync()` at priority 50

#### Scenario: Escape clears search
- **WHEN** user is typing in search and presses Esc
- **THEN** the search term SHALL be cleared and results hidden

#### Scenario: Escape closes payment modal
- **WHEN** `CashPaymentModal` or card payment modal is open and user presses Esc
- **THEN** the modal SHALL close

### Requirement: Receipt closes via Escape
The receipt view SHALL close when the user presses Escape, in all contexts where a Receipt is displayed.

#### Scenario: Receipt closes after sale completion
- **WHEN** a sale is completed and the Receipt is shown (`completedSale != null`)
- **AND** user presses Escape
- **THEN** the Receipt SHALL close and return to the checkout screen

#### Scenario: Receipt preview closes via Escape
- **WHEN** the receipt preview is shown (`IsPreview=true`) and user presses Escape
- **THEN** the preview SHALL close and return to the checkout cart

#### Scenario: Receipt closes in pending orders sidebar
- **WHEN** a Receipt is shown via `PendingOrdersSidebar` and user presses Escape
- **THEN** the Receipt SHALL close

#### Scenario: Receipt closes in sales history
- **WHEN** a Receipt is shown via `SalesHistory` and user presses Escape
- **THEN** the Receipt SHALL close

### Requirement: Receipt registers its own Escape handler
`Receipt.razor` SHALL register its own Escape handler via `KeyboardShortcutService` instead of relying on parent components.

#### Scenario: Receipt Escape handler registered on init
- **WHEN** `Receipt.razor` initializes
- **THEN** it SHALL register an Escape handler at priority 90 with `canExecute: () => Sale != null`
- **AND** the handler SHALL invoke `OnNewSale`

#### Scenario: Receipt disposes Escape handler
- **WHEN** `Receipt.razor` is disposed
- **THEN** its Escape handler SHALL be unregistered

### Requirement: No global JS interop functions
The keyboard module SHALL NOT expose `window.__shortcutFocus` or `window.__shortcutClick` as global functions.

#### Scenario: No global shortcut functions
- **WHEN** the keyboard module is loaded
- **THEN** `window.__shortcutFocus` SHALL be undefined
- **AND** `window.__shortcutClick` SHALL be undefined

### Requirement: No dead .NET shortcut events
The `KeyboardShortcutService` SHALL NOT expose `CtrlK`, `CtrlP`, or `CtrlL` events, nor their corresponding `[JSInvokable]` methods. `PosLayout.razor` SHALL NOT contain handlers for these removed events.

#### Scenario: No CtrlK event in service
- **WHEN** inspecting `KeyboardShortcutService`
- **THEN** there SHALL be no `CtrlK`, `CtrlP`, or `CtrlL` events

#### Scenario: No CtrlK handler in PosLayout
- **WHEN** inspecting `PosLayout.razor`
- **THEN** there SHALL be no `OnCtrlK`, `OnCtrlP`, or `OnCtrlL` methods
- **AND** no subscriptions to these events in `OnInitializedAsync` or `DisposeAsync`

### Verification checklist

- [ ] Keyboard shortcuts in a dedicated JS module — scenarios below stay green
- [ ] Existing Ctrl shortcuts preserved — scenarios below stay green
- [ ] Arrow keys navigate cart items — scenarios below stay green
- [ ] Delete key removes selected item — scenarios below stay green
- [ ] Ctrl+Shift+1..9 shortcuts to frequent products — scenarios below stay green
- [ ] Escape closes modals and clears search — scenarios below stay green
- [ ] Receipt closes via Escape — scenarios below stay green
- [ ] Receipt registers its own Escape handler — scenarios below stay green
- [ ] No global JS interop functions — scenarios below stay green
- [ ] No dead .NET shortcut events — scenarios below stay green

