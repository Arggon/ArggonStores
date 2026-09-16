---
spec_id: service-unit-tests-099
title: Service Unit Tests
status: implemented
created: 2026-09-16
---

# Spec: Service Unit Tests (service-unit-tests-099)

## Purpose

The POS's input pipeline — barcode scanner, cart state, keyboard shortcuts — lives in Blazor services that wrap JS interop. If these regress, cashiers cannot scan, totals go wrong, or shortcuts die, and only slow browser tests would notice. This spec scopes the unit-test layer for the three core Blazor services (`BarcodeScanService`, `CartState`, `KeyboardShortcutService`) in `tests/ArggonStores.Web.Tests/Services/`: every behavior is exercised with mocked `IJSRuntime`/JS-module mocks so lifecycle idempotency, validation, events, and state math are verified without a browser. API-side Application service unit tests are owned by `spec_id` application-service-unit-tests-007; determinism rules for the shared static LocalStorage cache these tests touch are owned by `spec_id` test-suite-determinism-129.

*Provenance: migrated from `openspec/specs/service-unit-tests/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

`BarcodeScanService` and `KeyboardShortcutService` SHALL manage their JS-module lifecycle idempotently (start/stop/dispose each no-op when already in that state) and SHALL surface scan or shortcut events only for valid input (barcodes of at least 3 non-empty characters; each JS callback firing exactly its own event). `CartState` SHALL load persisted carts from localStorage at initialization (tolerating invalid JSON by starting empty), merge duplicate unit items on add, keep weight items as separate lines, adjust selection on remove, recalculate line totals on every quantity change, and expose subtotal/tax/total rounded to 2 decimals. JS interop failures during start/stop/dispose SHALL be handled without crashing the service — silently for `BarcodeScanService`, logged as warnings for `KeyboardShortcutService`.

## Acceptance criteria

### Requirement: BarcodeScanService start/stop lifecycle
The BarcodeScanService SHALL manage JS interop module lifecycle with idempotent start and stop.

#### Scenario: StartListeningAsync imports JS module
- **WHEN** StartListeningAsync is called for the first time
- **THEN** it imports "./js/barcode.js" via IJSRuntime
- **AND** it calls "startListening" on the module with DotNetObjectReference, keyGapMs, and bufferTimeoutMs
- **AND** _isListening is set to true

#### Scenario: StartListeningAsync is idempotent
- **WHEN** StartListeningAsync is called while already listening
- **THEN** no JS interop calls are made

#### Scenario: StartListeningAsync handles JS failure
- **WHEN** StartListeningAsync is called and the JS import throws
- **THEN** the exception is caught silently
- **AND** _isListening remains false

#### Scenario: StopListeningAsync calls JS stop
- **WHEN** StopListeningAsync is called while listening
- **THEN** it calls "stopListening" on the module
- **AND** _isListening is set to false

#### Scenario: StopListeningAsync is idempotent
- **WHEN** StopListeningAsync is called while not listening
- **THEN** no JS interop calls are made

#### Scenario: StopListeningAsync handles JS failure
- **WHEN** StopListeningAsync is called and JS interop throws
- **THEN** the exception is caught silently

### Requirement: BarcodeScanService barcode validation and events
The BarcodeScanService SHALL validate barcode input and fire events only for valid scans.

#### Scenario: Valid barcode fires events
- **WHEN** OnBarcodeScanned is called with a barcode of 3 or more characters
- **THEN** BarcodeScanned event fires with the barcode
- **AND** ScanSucceeded event fires

#### Scenario: Null barcode does not fire events
- **WHEN** OnBarcodeScanned is called with null
- **THEN** no events fire

#### Scenario: Empty barcode does not fire events
- **WHEN** OnBarcodeScanned is called with an empty string
- **THEN** no events fire

#### Scenario: Whitespace barcode does not fire events
- **WHEN** OnBarcodeScanned is called with whitespace
- **THEN** no events fire

#### Scenario: Short barcode does not fire events
- **WHEN** OnBarcodeScanned is called with a barcode shorter than 3 characters
- **THEN** no events fire

### Requirement: BarcodeScanService disposal
The BarcodeScanService SHALL clean up JS resources on disposal, with idempotent guard.

#### Scenario: DisposeAsync stops listening and disposes module
- **WHEN** DisposeAsync is called while listening with a module loaded
- **THEN** it calls "stopListening" on the module
- **AND** it disposes the module reference

#### Scenario: DisposeAsync without listening only disposes module
- **WHEN** DisposeAsync is called while not listening but with a module loaded
- **THEN** it does NOT call "stopListening"
- **AND** it disposes the module reference

#### Scenario: DisposeAsync is idempotent
- **WHEN** DisposeAsync is called twice
- **THEN** the second call does nothing

#### Scenario: DisposeAsync handles JS errors
- **WHEN** DisposeAsync is called and JS interop throws
- **THEN** the exception is caught silently

### Requirement: CartState initialization
The CartState SHALL load persisted cart data from localStorage on initialization.

#### Scenario: InitializeAsync loads stored data
- **WHEN** InitializeAsync is called and localStorage has valid cart data
- **THEN** the items are deserialized and loaded into state
- **AND** OnChange is fired

#### Scenario: InitializeAsync with empty storage
- **WHEN** InitializeAsync is called and localStorage is empty
- **THEN** the items list remains empty
- **AND** OnChange is NOT fired

#### Scenario: InitializeAsync with invalid JSON
- **WHEN** InitializeAsync is called and localStorage has invalid JSON
- **THEN** the exception is caught silently
- **AND** the items list remains empty

### Requirement: CartState add item
The CartState SHALL add items to the cart, merging duplicates for unit-type products.

#### Scenario: Add unit item — new product
- **WHEN** AddItem is called with a unit-type product that is not in the cart
- **THEN** a new CartItem is created and added
- **AND** the cart is persisted to localStorage
- **AND** OnChange fires

#### Scenario: Add unit item — existing product merges quantity
- **WHEN** AddItem is called with a unit-type product already in the cart
- **THEN** the existing item's quantity is incremented
- **AND** LineTotal is recalculated
- **AND** the cart is persisted
- **AND** OnChange fires

#### Scenario: Add weight item
- **WHEN** AddItem is called with a weight-type product
- **THEN** a new CartItem is created with the given weight and Quantity=1
- **AND** the cart is persisted
- **AND** OnChange fires

### Requirement: CartState remove item
The CartState SHALL remove items by index and adjust selection.

#### Scenario: Remove item at valid index
- **WHEN** RemoveItem is called with a valid index
- **THEN** the item is removed from the list
- **AND** the cart is persisted
- **AND** OnChange fires

#### Scenario: Remove item at invalid index
- **WHEN** RemoveItem is called with an index < 0 or >= Count
- **THEN** nothing changes

#### Scenario: Remove item adjusts SelectedIndex
- **WHEN** RemoveItem is called and SelectedIndex was at the last item
- **THEN** SelectedIndex is adjusted to the new last item

### Requirement: CartState update quantity
The CartState SHALL update item quantity for both unit and weight types.

#### Scenario: Update quantity — unit item
- **WHEN** UpdateQuantity is called for a unit item with a positive integer
- **THEN** the item's Quantity is updated
- **AND** LineTotal is recalculated
- **AND** the cart is persisted
- **AND** OnChange fires

#### Scenario: Update quantity — weight item
- **WHEN** UpdateQuantity is called for a weight item with a positive decimal
- **THEN** the item's Weight is updated
- **AND** LineTotal is recalculated
- **AND** the cart is persisted
- **AND** OnChange fires

#### Scenario: Update quantity to zero or negative removes item
- **WHEN** UpdateQuantity is called with qty <= 0
- **THEN** RemoveItem is called for that index

#### Scenario: Update quantity at invalid index
- **WHEN** UpdateQuantity is called with index < 0 or >= Count
- **THEN** nothing changes

### Requirement: CartState clear and selection
The CartState SHALL support clearing the cart and navigating selection.

#### Scenario: ClearCart empties all items
- **WHEN** ClearCart is called
- **THEN** all items are removed
- **AND** SelectedIndex is set to -1
- **AND** the cart is persisted
- **AND** OnChange fires

#### Scenario: SelectNext increments selection
- **WHEN** SelectNext is called
- **THEN** SelectedIndex increments by 1 (capped at last index)
- **AND** OnChange fires

#### Scenario: SelectNext on empty cart
- **WHEN** SelectNext is called on an empty cart
- **THEN** SelectedIndex remains -1

#### Scenario: SelectPrevious decrements selection
- **WHEN** SelectPrevious is called
- **THEN** SelectedIndex decrements by 1 (capped at -1)
- **AND** OnChange fires

#### Scenario: SelectPrevious on empty cart
- **WHEN** SelectPrevious is called on an empty cart
- **THEN** SelectedIndex remains -1

#### Scenario: RemoveSelected with valid selection
- **WHEN** RemoveSelected is called and SelectedIndex >= 0
- **THEN** RemoveItem is called with SelectedIndex

#### Scenario: RemoveSelected without selection
- **WHEN** RemoveSelected is called and SelectedIndex < 0
- **THEN** nothing changes

### Requirement: CartState calculations
The CartState SHALL correctly calculate subtotal, tax, and total.

#### Scenario: GetSubTotal sums line totals
- **WHEN** GetSubTotal is called
- **THEN** it returns the sum of all LineTotal values, rounded to 2 decimal places

#### Scenario: GetTaxTotal sums line taxes
- **WHEN** GetTaxTotal is called
- **THEN** it returns the sum of all LineTotal * TaxRate values, rounded to 2 decimal places

#### Scenario: GetTotal sums subtotal and tax
- **WHEN** GetTotal is called
- **THEN** it returns GetSubTotal() + GetTaxTotal()

### Requirement: KeyboardShortcutService start/stop lifecycle
The KeyboardShortcutService SHALL manage JS interop module lifecycle with idempotent start and stop.

#### Scenario: StartListeningAsync imports JS module
- **WHEN** StartListeningAsync is called for the first time
- **THEN** it imports "./js/keyboard.js" via IJSRuntime
- **AND** it calls "startListening" on the module with DotNetObjectReference
- **AND** _isListening is set to true

#### Scenario: StartListeningAsync is idempotent
- **WHEN** StartListeningAsync is called while already listening
- **THEN** no JS interop calls are made

#### Scenario: StartListeningAsync handles failure gracefully
- **WHEN** StartListeningAsync is called and JS import throws
- **THEN** the exception is logged as a warning
- **AND** _isListening remains false

#### Scenario: StopListeningAsync calls JS stop
- **WHEN** StopListeningAsync is called while listening
- **THEN** it calls "stopListening" on the module
- **AND** _isListening is set to false

#### Scenario: StopListeningAsync is idempotent
- **WHEN** StopListeningAsync is called while not listening
- **THEN** no JS interop calls are made

#### Scenario: StopListeningAsync handles failure gracefully
- **WHEN** StopListeningAsync is called and JS interop throws
- **THEN** the exception is logged as a warning

### Requirement: KeyboardShortcutService event firing
The KeyboardShortcutService SHALL fire the correct event for each JS-invokable callback.

#### Scenario: OnCtrlNumber fires CtrlNumber
- **WHEN** OnCtrlNumber is called with number 3
- **THEN** CtrlNumber event fires with parameter 3

#### Scenario: OnArrowUp fires ArrowUp
- **WHEN** OnArrowUp is called
- **THEN** ArrowUp event fires

#### Scenario: OnArrowDown fires ArrowDown
- **WHEN** OnArrowDown is called
- **THEN** ArrowDown event fires

#### Scenario: OnDelete fires Delete
- **WHEN** OnDelete is called
- **THEN** Delete event fires

#### Scenario: OnEscape fires Escape
- **WHEN** OnEscape is called
- **THEN** Escape event fires

### Requirement: KeyboardShortcutService disposal
The KeyboardShortcutService SHALL clean up JS resources on disposal, with idempotent guard.

#### Scenario: DisposeAsync stops listening and disposes module
- **WHEN** DisposeAsync is called while listening with a module loaded
- **THEN** it calls "stopListening" on the module
- **AND** it disposes the module reference

#### Scenario: DisposeAsync is idempotent
- **WHEN** DisposeAsync is called twice
- **THEN** the second call does nothing

#### Scenario: DisposeAsync handles JS errors
- **WHEN** DisposeAsync is called and JS interop throws
- **THEN** the exception is logged as a warning

### Verification checklist

- [ ] BarcodeScanService start/stop lifecycle — scenarios below stay green
- [ ] BarcodeScanService barcode validation and events — scenarios below stay green
- [ ] BarcodeScanService disposal — scenarios below stay green
- [ ] CartState initialization — scenarios below stay green
- [ ] CartState add item — scenarios below stay green
- [ ] CartState remove item — scenarios below stay green
- [ ] CartState update quantity — scenarios below stay green
- [ ] CartState clear and selection — scenarios below stay green
- [ ] CartState calculations — scenarios below stay green
- [ ] KeyboardShortcutService start/stop lifecycle — scenarios below stay green
- [ ] KeyboardShortcutService event firing — scenarios below stay green
- [ ] KeyboardShortcutService disposal — scenarios below stay green

