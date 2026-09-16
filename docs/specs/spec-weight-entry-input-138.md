---
spec_id: weight-entry-input-138
title: Weight Entry Input
status: implemented
created: 2026-09-16
---

# Spec: Weight Entry Input (weight-entry-input-138)

## Purpose

Cashiers enter weights at typing speed: an input that reformats or re-rounds mid-keystroke corrupts the weight being charged. This capability scopes the POS modal weight input (`WeightEntryModal`) for weighable products: preserving the typed text during editing, parsing independently of the browser culture, and keeping the `+`/`−` controls in sync with the input. Scope boundary: this is the POS cashier flow, not the storefront customer flow (`storefront-weight-entry-127`); the weight-granularity contract with the server is owned by `server-cart-unit-type-095`.

## Synopsis

The POS weight input shows exactly what the cashier typed while editing — no per-keystroke reformatting or rounding — and re-syncs its text only when the `+`/`−` controls adjust the value in 0.1 kg steps. Parsing uses the invariant culture, so the "." decimal separator emitted by the HTML number input is interpreted correctly regardless of browser locale. A weight below or equal to zero, above 100, or above the available stock blocks the add with a visible validation message.

## Acceptance criteria

### Requirement: Weight entry input preserves typed text
The weight input in the POS weight modal SHALL preserve the raw text the cashier types while editing, without reformatting or rounding on each keystroke.

#### Scenario: Typing a multi-digit weight
- **WHEN** the cashier types "15" in the weight input
- **THEN** the input displays "15" (not "1.1" or "15.0")
- **AND** the parsed weight is 15 kg

#### Scenario: Appending a digit to an existing weight
- **WHEN** the cashier types "8" and then appends "1"
- **THEN** the input displays "81" and the parsed weight is 81 kg

#### Scenario: Typing a decimal weight
- **WHEN** the cashier types "1.5" in the weight input
- **THEN** the input displays "1.5" and the parsed weight is 1.5 kg

### Requirement: Weight parsing is culture-independent
The weight modal SHALL parse the input using the invariant culture so the "." decimal separator emitted by the HTML number input is always interpreted correctly regardless of browser locale.

#### Scenario: Parsing in a comma-decimal locale
- **WHEN** the browser locale uses "," as decimal separator (e.g. es-AR) and the cashier types "8.5"
- **THEN** the parsed weight SHALL be 8.5 kg (not 85)

### Requirement: Increment/decrement controls stay in sync with the input
The "+" and "−" buttons SHALL adjust the weight in 0.1 kg steps and update the input text to match the adjusted value.

#### Scenario: Increment from empty input
- **WHEN** the weight input is empty and the cashier presses "+"
- **THEN** the input displays "0.1" and the parsed weight is 0.1 kg

#### Scenario: Increment after manual typing
- **WHEN** the cashier types "1" and then presses "+"
- **THEN** the input displays "1.1" and the parsed weight is 1.1 kg

#### Scenario: Decrement never goes below zero
- **WHEN** the weight is 0.1 and the cashier presses "−"
- **THEN** the input displays "0" and the parsed weight is 0 kg

#### Scenario: Unparseable input blocks the add
- **WHEN** the cashier types text the input cannot parse as a decimal and confirms
- **THEN** the parse error leaves the parsed weight at zero, no validation message is shown, and the add is blocked

#### Scenario: Weight above the hard limit is rejected
- **WHEN** the cashier enters a weight greater than 100 and confirms
- **THEN** the modal shows "El peso no puede exceder 100." and the item is not added

#### Scenario: Weight above available stock is rejected
- **WHEN** the cashier enters a weight greater than the available stock (stock minus in-cart weight for the product) and confirms
- **THEN** the modal shows a stock-insufficiency message with the available quantity and the item is not added

### Verification checklist

- [ ] Weight entry input preserves typed text — scenarios below stay green
- [ ] Weight parsing is culture-independent — scenarios below stay green
- [ ] Increment/decrement controls stay in sync with the input — scenarios below stay green

