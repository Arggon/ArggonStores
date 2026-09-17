---
spec_id: weight-entry-input-138
title: Weight Entry Input
status: implemented
created: 2026-09-16
---

# Spec: Weight Entry Input (weight-entry-input-138)

## Purpose

Cashiers enter weights at typing speed: an input that reformats or re-rounds mid-keystroke corrupts the weight being charged. This capability scopes weight entry in the POS weight modal (`WeightEntryModal`) for weighable products: preserving the typed text during editing and committing it as a step-valid, stock-clamped draft. Number entry itself is delegated to the shared quantity stepper primitive, whose parsing, snapping, and clamping contract is owned by `storefront-weight-entry-127`; this capability owns the POS-observable behavior around it. Scope boundary: this is the POS cashier flow, not the storefront customer flow; the weight-granularity contract with the server is owned by `server-cart-unit-type-095`, and the stock cap semantics of the modal are owned by `pos-stock-validation-081`.

## Synopsis

The POS weight input shows exactly what the cashier typed while editing — no per-keystroke reformatting or rounding — and commits the value on change, blur, or Enter. The shared stepper snaps the committed weight onto the canonical 0.01 kg grid (at most 2 decimal places — the rule shared with stock reception and the server's validation) and clamps it at the available stock (stock minus in-cart weight), so the confirm payload is always a quantity the server accepts. The `+`/`−` controls adjust the weight in 0.1 kg convenience steps and re-sync the input text. Confirm and cancel (including Escape) stay owned by the modal: confirm applies exactly the committed weight and is blocked while the draft is not within `(0, available stock]`.

## Acceptance criteria

### Requirement: Weight entry input preserves typed text
The weight input in the POS weight modal SHALL preserve the raw text the cashier types while editing, without reformatting or rounding on each keystroke, and SHALL commit the edited value only on change, blur, or Enter.

#### Scenario: Typing a multi-digit weight
- **WHEN** the cashier types "15" in the weight input
- **THEN** the input displays "15" (not "1.1" or "15.0")
- **AND** no weight is committed while the edit is in progress

#### Scenario: Committing a multi-digit weight
- **WHEN** the cashier commits the edit (blur or Enter) after typing "15"
- **THEN** the committed weight is 15 kg and the estimated subtotal reflects it

#### Scenario: Appending a digit to an existing weight
- **WHEN** the cashier types "8" and then appends "1"
- **THEN** the input displays "81" and committing yields 81 kg

#### Scenario: Typing a decimal weight
- **WHEN** the cashier types "1.5" in the weight input and commits
- **THEN** the input displays "1.5" and the committed weight is 1.5 kg

### Requirement: Committed weight is grid-valid and stock-clamped
The modal SHALL commit the entered weight through the shared stepper: the committed weight SHALL be snapped to the canonical 0.01 kg grid (at most 2 decimal places) and SHALL NOT exceed the available stock for the product. The confirm callback SHALL receive exactly the committed weight.

#### Scenario: Two-decimal weight commits unchanged
- **WHEN** the cashier types "1.75" and commits
- **THEN** the committed weight is 1.75 kg (already on the 0.01 kg grid) and confirming carries 1.75 to the cart

#### Scenario: Off-grid weight snaps on commit
- **WHEN** the cashier types "1.555" and commits
- **THEN** the committed weight is 1.56 kg (midpoints round away from zero) and confirming carries 1.56 to the cart

#### Scenario: Typed weight above stock clamps at the stock
- **WHEN** the available stock is 5 kg and the cashier types "6" and commits
- **THEN** the committed weight is 5.0 kg, no validation message is shown, and the "Agregar al Carrito" button adds the clamped weight

### Requirement: Increment/decrement controls stay in sync with the input
The "+" and "−" buttons SHALL adjust the weight in 0.1 kg steps, update the input text to match the adjusted value, and SHALL NOT move the weight below zero.

#### Scenario: Increment from empty input
- **WHEN** the weight input is empty and the cashier presses "+"
- **THEN** the input displays "0.1" and the committed weight is 0.1 kg

#### Scenario: Increment after manual typing
- **WHEN** the cashier types "1", commits, and presses "+"
- **THEN** the input displays "1.1" and the committed weight is 1.1 kg

#### Scenario: Decrement never goes below zero
- **WHEN** the weight is 0 and the cashier presses "−"
- **THEN** the "−" control is disabled and the weight remains 0

#### Scenario: Unparseable input blocks the commit
- **WHEN** the cashier commits text the input cannot parse as a decimal
- **THEN** the committed weight stays at its previous value, no validation message is shown, and the add stays blocked while no positive weight is committed

### Requirement: Defensive over-stock validation
The modal SHALL block the add and show a stock-insufficiency message when the draft weight exceeds the available stock. Because the stepper clamps committed values at the available stock, this state SHALL be reachable only defensively (available stock shrinking after render), not through the input controls.

#### Scenario: Over-stock draft rejects the add
- **WHEN** the draft weight exceeds the available stock and the cashier presses "Agregar al Carrito"
- **THEN** the modal shows a stock-insufficiency message with the available quantity, the button is disabled, and the confirm callback is not invoked

### Verification checklist

- [ ] Weight entry input preserves typed text — scenarios below stay green
- [ ] Committed weight is step-valid and stock-clamped — scenarios below stay green
- [ ] Increment/decrement controls stay in sync with the input — scenarios below stay green
- [ ] Defensive over-stock validation — scenarios below stay green
