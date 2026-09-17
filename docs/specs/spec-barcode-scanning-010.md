---
spec_id: barcode-scanning-010
title: Barcode Scanning
status: implemented
created: 2026-09-16
---

# Spec: Barcode Scanning (barcode-scanning-010)

## Purpose

Let cashiers enter products with hardware HID barcode scanners instead of typing SKU
searches. The capability owns scanner detection (distinguishing rapid scanner bursts
from human typing), duplicate-read suppression, capture inside focused inputs, and
the visual scan feedback — so pages only consume a single `BarcodeScanned` event per
accepted read. Invariant: a human typing must never trigger a scan, and a scan must
never inject characters into a focused field.

*Migrated verbatim from `openspec/specs/barcode-scanning/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); synopsis and error paths rewritten
per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

The POS layout starts the scanner listener (`BarcodeScanService.StartListeningAsync()`)
on first render and stops it on dispose; the service loads the `js/barcode.js` module
which listens to global keydown events. The module classifies a scanner burst as
keystrokes arriving less than 50 ms apart (both thresholds configurable) terminated by
Enter, and fires `OnBarcodeScanned` on the .NET service only for buffered values of at
least 3 characters. An identical barcode read within a 1500 ms cooldown window
(configurable) is discarded, and OS auto-repeat keydown events never enter the buffer.
Scans are captured even when keyboard focus is inside an input, textarea, or
contentEditable element, and the best-effort revert removes the few burst characters
that reached the field before classification. Each accepted read plays a confirmation
beep and, on the POS page, adds the product to the cart directly (continuous scan)
without modals, except weight-sold products which open the weight-entry modal owned by
`pos-add-item-modal-072`.

## Acceptance criteria

### Requirement: Barcode scanner uses BarcodeScanService in PosLayout
The PosLayout SHALL use `BarcodeScanService.StartListeningAsync()` instead of inline `eval()` JS for barcode scanning.

#### Scenario: PosLayout starts barcode scanning on first render
- **WHEN** `PosLayout.OnAfterRenderAsync(firstRender=true)` executes
- **THEN** the system SHALL call `BarcodeScanService.StartListeningAsync()` instead of `JSRuntime.InvokeVoidAsync("eval", ...)`

#### Scenario: PosLayout stops barcode scanning on dispose
- **WHEN** `PosLayout.Dispose()` executes
- **THEN** the system SHALL call `BarcodeScanService.StopListeningAsync()`

#### Scenario: Listener start failure does not break the POS
- **WHEN** `StartListeningAsync` cannot import `js/barcode.js` or the browser rejects the listener (module missing, unsupported APIs)
- **THEN** the service logs a warning and the POS continues to operate without scanning; no exception escapes to the caller

### Requirement: Barcode scanner handles physical scanner input
The system SHALL detect physical barcode scanners by buffering rapid keystrokes (gap < 50ms) and firing on Enter key.

#### Scenario: Barcode scanned successfully
- **WHEN** a physical scanner sends rapid keystrokes followed by Enter
- **THEN** the system SHALL invoke the .NET callback `OnBarcodeScanned` with the buffered string (≥3 chars)

#### Scenario: Manual typing does not trigger scan
- **WHEN** a user types slowly (gap > 50ms between keystrokes)
- **THEN** the buffer SHALL reset and no scan event SHALL fire on Enter

#### Scenario: Overlapping scans during processing are rejected, not queued
- **WHEN** a new scan event fires on the POS page while a previous scan's product lookup is still in progress (`_isProcessingScan` is set)
- **THEN** the page SHALL discard the new scan event without queuing it (each accepted scan resolves exactly one cart mutation) and SHALL surface a neutral, non-error status notice ("Escaneo omitido: se está procesando el escaneo anterior") so the cashier knows the read produced no cart change (task-pos-surface-silent-failures-to-cashier)

#### Scenario: Product lookup fails
- **WHEN** the product-by-barcode request throws (network/API failure)
- **THEN** the page logs the error and shows the error-styled message "Error al buscar el producto escaneado"; the cart is unchanged

#### Scenario: Scanned barcode matches no product
- **WHEN** the product lookup returns no product for the scanned barcode
- **THEN** the page shows the error-styled message "Producto no encontrado: {barcode}" and the cart is unchanged

### Requirement: Duplicate scan suppression
The system SHALL suppress a scanned barcode that is identical to the previously accepted scan when it arrives within a configurable cooldown window (default 1500ms).

#### Scenario: Immediate re-read of same barcode is ignored
- **WHEN** the scanner emits two complete reads of the same barcode within the cooldown window
- **THEN** only the first read SHALL produce a scan event; the second SHALL be discarded silently

#### Scenario: Intentional repeat after cooldown is accepted
- **WHEN** the same barcode is scanned again after the cooldown window has elapsed
- **THEN** the scan SHALL fire normally and the product SHALL be added to the cart again

#### Scenario: Different barcode is never suppressed
- **WHEN** a different barcode is scanned immediately after a previous successful scan
- **THEN** the scan SHALL fire normally

### Requirement: Buffer hygiene on incomplete scans
The scanner detection logic SHALL clear the keystroke buffer whenever Enter is received, regardless of whether the buffered value meets the minimum length.

#### Scenario: Short buffered value does not corrupt the next scan
- **WHEN** Enter arrives while fewer than 3 characters are buffered
- **THEN** no scan event SHALL fire and the buffer SHALL be empty for the next scan

### Requirement: Auto-repeat keys are ignored
The scanner detection logic SHALL ignore key auto-repeat events generated by the operating system.

#### Scenario: Held key outside inputs does not fabricate a scan
- **WHEN** a key is held down outside any editable element, producing repeated keydown events (`e.repeat` is true)
- **THEN** repeated events SHALL not append to the scan buffer and no scan SHALL fire

### Requirement: Scanner input is captured inside editable elements
The system SHALL detect and intercept scanner keystroke bursts even when keyboard focus is inside an editable element, preventing scan text from being typed into the element.

#### Scenario: Scan with focus in POS search box adds product to cart
- **WHEN** a physical scan burst (rapid keystrokes followed by Enter) occurs while an input field has focus
- **THEN** the system SHALL deliver the scan event normally, add the product to the cart, and inject no characters into the focused input

#### Scenario: Human typing in inputs is unaffected
- **WHEN** a user types slowly inside an editable element with gaps greater than the key-gap threshold
- **THEN** all keystrokes SHALL reach the element as normal text and no scan event SHALL fire

#### Scenario: Enter inside a field with no valid scan buffered is not swallowed
- **WHEN** Enter is pressed inside an editable element while fewer than 3 characters are buffered
- **THEN** the keydown SHALL reach the field's normal behavior (no `preventDefault`) and no scan SHALL fire

### Requirement: Feedback visual on successful scan
The system SHALL provide visual and audible feedback when a barcode is successfully scanned.

#### Scenario: Flash green on scan
- **WHEN** `ScanSucceeded` event fires on `BarcodeScanService`
- **THEN** a CSS class `scan-flash` SHALL be added to the layout for 500ms, showing a green border/overlay animation

#### Scenario: Confirmation beep on accepted read
- **WHEN** a buffered value passes duplicate suppression and is dispatched
- **THEN** the JS module plays a short (approximately 120 ms, 880 Hz) confirmation beep via the Web Audio API; if Web Audio is unavailable the beep is skipped silently

#### Scenario: Suppressed duplicate shows no feedback
- **WHEN** a scan is suppressed as a duplicate within the cooldown window
- **THEN** no `ScanSucceeded` event SHALL fire and no visual or audible feedback SHALL be shown

### Requirement: Configurable debounce and timeout
The barcode scanner SHALL support configurable `KEY_GAP_MS` and `BUFFER_TIMEOUT_MS` values passed from .NET to the JS module.

#### Scenario: Custom timeout from configuration
- **WHEN** `BarcodeScanService.StartListeningAsync(keyGapMs=100, bufferTimeoutMs=200)` is called
- **THEN** the JS module SHALL use 100ms for key gap detection and 200ms for buffer timeout

### Requirement: Continuous scan adds products without blocking
The system SHALL support adding products directly to cart on scan without blocking for modals, using default quantity (1 unit or 1kg). Cart mutation and stock contracts for the resulting add are owned by `pos-add-item-modal-072` and `pos-stock-atomic-deduction-080`.

#### Scenario: Scan adds product directly to cart
- **WHEN** a barcode is scanned and the product is found
- **THEN** the product SHALL be added to `CartState` with default quantity 1 (unit) or 1 (kg)

#### Scenario: Scan continuo for unit product adds directly
- **WHEN** a barcode is scanned for a unit-type product
- **THEN** the product SHALL be added to cart with quantity 1 (no modal)

#### Scenario: Scan continuo for weight product shows modal
- **WHEN** a barcode is scanned for a weight-type product
- **THEN** the system SHALL show the weight modal (not add automatically)

### Verification checklist

- [ ] Barcode scanner uses BarcodeScanService in PosLayout — scenarios below stay green
- [ ] Barcode scanner handles physical scanner input — scenarios below stay green
- [ ] Duplicate scan suppression — scenarios below stay green
- [ ] Buffer hygiene on incomplete scans — scenarios below stay green
- [ ] Auto-repeat keys are ignored — scenarios below stay green
- [ ] Scanner input is captured inside editable elements — scenarios below stay green
- [ ] Feedback visual on successful scan — scenarios below stay green
- [ ] Configurable debounce and timeout — scenarios below stay green
- [ ] Continuous scan adds products without blocking — scenarios below stay green
