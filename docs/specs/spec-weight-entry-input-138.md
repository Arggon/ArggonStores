---
spec_id: weight-entry-input-138
title: Weight Entry Input
status: implemented
created: 2026-09-16
---

# Spec: Weight Entry Input (weight-entry-input-138)

## Purpose

Defines the behavior of the POS modal weight input (`WeightEntryModal`) for weighable products: it preserves the typed text during editing, parses independently of the culture, and keeps the `+`/`−` controls in sync.

## Design

Migrated verbatim from `openspec/specs/weight-entry-input/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`weight-entry-input` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Verification checklist

- [ ] Weight entry input preserves typed text — scenarios below stay green
- [ ] Weight parsing is culture-independent — scenarios below stay green
- [ ] Increment/decrement controls stay in sync with the input — scenarios below stay green

