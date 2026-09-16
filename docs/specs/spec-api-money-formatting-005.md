---
spec_id: api-money-formatting-005
title: API Money Formatting
status: implemented
created: 2026-09-16
---

# Spec: API Money Formatting (api-money-formatting-005)

## Purpose

# api-money-formatting Specification

Define canonical, locale-independent money formatting for API-rendered documents (receipts): every money amount renders through a single formatting helper using the invariant culture and the configured currency symbol, so generated receipts are deterministic regardless of the server's locale.

## Design

Migrated verbatim from `openspec/specs/api-money-formatting/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`api-money-formatting` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Canonical receipt money formatting
The API SHALL render all money amounts in generated receipts through a single formatting helper that produces the canonical format `$1,234.56` — dollar-style currency symbol followed by an amount with thousands grouping and exactly two decimal places — using the invariant culture so output is identical regardless of the server's locale. No receipt rendering code SHALL format money inline.

#### Scenario: Receipt amounts are invariant-culture deterministic
- **WHEN** a receipt is generated on a host whose current culture uses comma as the decimal separator
- **THEN** every money amount on the receipt renders with the invariant format (e.g., `1234.50` → `$1,234.50`)

#### Scenario: All receipt money cells use the shared helper
- **WHEN** a receipt renders line item prices, line totals, subtotal, tax, total, cash tendered, or change given
- **THEN** each amount is produced by the canonical money formatting helper

### Requirement: Configurable currency symbol
The receipt formatter SHALL take its currency symbol from `PosSettings.CurrencySymbol` (defaulting to `"$"`), so that the symbol is configurable without code changes.

#### Scenario: Receipt uses the configured symbol
- **WHEN** `PosSettings.CurrencySymbol` is set to a value other than the default
- **THEN** receipt amounts are prefixed with the configured symbol instead of `"$"`

### Verification checklist

- [ ] Canonical receipt money formatting — scenarios below stay green
- [ ] Configurable currency symbol — scenarios below stay green

