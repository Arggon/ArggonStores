---
spec_id: api-money-formatting-005
title: API Money Formatting
status: implemented
created: 2026-09-16
---

# Spec: API Money Formatting (api-money-formatting-005)

## Purpose

Server-rendered receipts must be byte-for-byte deterministic: a host running under a comma-decimal locale (e.g. `pt-BR`) must never produce `1.234,56` where the canonical format is `$1,234.56`. All money rendering in API-generated receipts therefore flows through one invariant-culture helper owned by this spec (`ReceiptFormatting.FormatMoney`), keeping receipt output locale-independent and the currency symbol operator-configurable.

## Synopsis

Every money amount in a generated receipt — line item prices, line totals, subtotal, tax, total, cash tendered, change given — renders through `ReceiptFormatting.FormatMoney`, which formats the amount with the invariant culture's `N2` format (thousands grouping, exactly two decimal places) prefixed by the currency symbol. The symbol comes from `PosSettings.CurrencySymbol`, defaulting to `"$"`. A blank or whitespace symbol falls back to the default. No receipt rendering code formats money inline.

## Acceptance criteria

### Requirement: Canonical receipt money formatting
The API SHALL render all money amounts in generated receipts through a single formatting helper that produces the canonical format `$1,234.56` — currency symbol followed by an invariant-culture `N2` amount (thousands grouping, exactly two decimal places) — so output is identical regardless of the server's locale. No receipt rendering code SHALL format money inline.

#### Scenario: Receipt amounts are invariant-culture deterministic
- **WHEN** a receipt is generated on a host whose current culture uses comma as the decimal separator
- **THEN** every money amount on the receipt renders with the invariant format (e.g. `1234.5` → `$1,234.50`)

#### Scenario: All receipt money cells use the shared helper
- **WHEN** a receipt renders line item prices, line totals, subtotal, tax, total, cash tendered, or change given
- **THEN** each amount is produced by the canonical money formatting helper

### Requirement: Configurable currency symbol with safe default
The receipt formatter SHALL take its currency symbol from `PosSettings.CurrencySymbol` (defaulting to `"$"`), and SHALL fall back to `"$"` when the configured symbol is null, empty, or whitespace.

#### Scenario: Receipt uses the configured symbol
- **WHEN** `PosSettings.CurrencySymbol` is set to a value other than the default
- **THEN** receipt amounts are prefixed with the configured symbol instead of `"$"`

#### Scenario: Blank configured symbol falls back to default
- **WHEN** `PosSettings.CurrencySymbol` is null, empty, or whitespace
- **THEN** receipt amounts are prefixed with `"$"`

### Verification checklist

- [ ] Canonical receipt money formatting — generate a receipt under a comma-decimal culture; assert invariant `N2` output through the single helper
- [ ] Configurable currency symbol with safe default — set a custom symbol (assert it is used), then set blank (assert `"$"`)

*Migrated from `openspec/specs/api-money-formatting/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
