---
spec_id: sales-time-display-094
title: Sales Time Display
status: implemented
created: 2026-09-16
---

# Spec: Sales Time Display (sales-time-display-094)

## Purpose

# sales-time-display Specification

Presents sale, order, cash-shift, and stock-movement timestamps to users in the store's configured business timezone instead of raw UTC, on screen and on printed receipts, including receipt numbering derived from the store's local calendar day.

## Design

Migrated verbatim from `openspec/specs/sales-time-display/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`sales-time-display` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Sales and order timestamps display in the store's timezone

The system SHALL display sale, order, shift, and stock-movement timestamps to users in the store's configured timezone, using the store's local calendar day and clock. Timestamps SHALL NOT be displayed as raw UTC values.

#### Scenario: Late-evening sale shows the store's local time

- **WHEN** a sale is created at 23:30 on a given calendar day in a store whose timezone is UTC-3
- **THEN** the sales history and the sale detail SHALL show 23:30 of that same calendar day

#### Scenario: Order created near UTC midnight shows the correct day

- **WHEN** an order is paid at 01:15 store-local time (22:15 UTC of the previous day)
- **THEN** the order detail SHALL show 01:15 of the store's local calendar day

#### Scenario: Cash shift timestamps show the store's local time

- **WHEN** a user views cash shift lists, reconciliation screens, or shift reports
- **THEN** open and close times SHALL be shown in the store's timezone

### Requirement: Printed receipts show the store's local time

Printed receipts SHALL show the sale timestamp converted to the store's timezone, and the daily portion of the receipt number SHALL be derived from the store's local calendar day.

#### Scenario: Receipt reflects the store's wall clock

- **WHEN** a receipt is printed for a sale created at 23:30 store-local time
- **THEN** the printed timestamp SHALL read 23:30 of the store's local calendar day

#### Scenario: Receipt number uses the store's local calendar day

- **WHEN** a sale is created at 00:30 store-local time on March 3rd (which is still March 2nd in UTC)
- **THEN** the receipt number's date portion SHALL correspond to March 3rd

### Requirement: Timezone resolution fallback chain

When displaying or converting timestamps, the system SHALL resolve the target timezone in this order: the store's configured timezone; if none is configured, the browser-detected timezone; otherwise UTC.

#### Scenario: Store timezone not yet configured

- **WHEN** a store has no timezone configured and a user views sales history from a device set to a non-UTC timezone
- **THEN** timestamps SHALL be shown in the browser-detected timezone

#### Scenario: No store timezone and no browser detection available

- **WHEN** the store has no timezone configured and browser detection is unavailable
- **THEN** timestamps SHALL be shown in UTC

#### Scenario: Configured store timezone takes precedence

- **WHEN** a store has a configured timezone different from the viewing device's timezone
- **THEN** timestamps SHALL be shown in the store's configured timezone

### Requirement: Timezone changes affect subsequent rendering

After the store's settings are updated with a new timezone, subsequent views of sales and order timestamps SHALL render using the newly configured timezone without requiring users to re-authenticate. A short cache window (aligned with the settings cache budget) MAY delay visibility; no re-authentication or data refresh beyond normal navigation SHALL be required.

#### Scenario: Manager changes the store's timezone

- **WHEN** a Manager updates the store's timezone and any user opens the sales history afterwards
- **THEN** all displayed timestamps SHALL reflect the newly configured timezone

### Verification checklist

- [ ] Sales and order timestamps display in the store's timezone — scenarios below stay green
- [ ] Printed receipts show the store's local time — scenarios below stay green
- [ ] Timezone resolution fallback chain — scenarios below stay green
- [ ] Timezone changes affect subsequent rendering — scenarios below stay green

