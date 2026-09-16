---
spec_id: cash-management-026
title: Cash Management
status: implemented
created: 2026-09-16
---

# Spec: Cash Management (cash-management-026)

## Purpose

Manage cash register operations, including cash shift lifecycle, transaction tracking, and reconciliation for POS sales.

## Synopsis

The register runs on cash shifts: a cashier opens a shift with a non-negative opening balance (at most one open shift per cashier, enforced even under concurrent opens), records pay-ins, pay-outs, sales, and voids as transactions that move the shift's expected balance, and closes the shift by declaring a closing balance whose difference from the expected balance is recorded as a closing adjustment. Closed shifts enter reconciliation: zero difference auto-approves, otherwise the shift stays pending until a manager approves it or corrects the declared amount (reversing the original adjustment and recording a corrected one), with separation of duties enforced by the store's `RequireIndependentApprover` setting defaulting to on. Managers get paginated shift history and pending-reconciliation lists scoped to their store; all cash operations are role-restricted and store-scoped. A cash sale and its shift transaction are persisted atomically, and a sale is rejected outright when the cashier has no open shift.

## Acceptance criteria

### Requirement: Open cash shift
A cashier SHALL open a cash shift with an opening balance before operating the register.

#### Scenario: Cashier opens a shift
- **WHEN** a cashier starts a shift with a non-negative opening balance
- **THEN** the system SHALL create an open cash shift for the cashier and store
- **THEN** the system SHALL record an opening transaction with the opening balance

#### Scenario: Cashier already has an open shift
- **WHEN** a cashier attempts to open a shift while an open shift exists
- **THEN** the system SHALL reject the request with a validation error

### Requirement: Close cash shift
A cashier SHALL close their open shift by declaring the closing balance.

#### Scenario: Closing shift with matching balance
- **WHEN** a cashier closes the shift with a closing balance that equals the expected balance
- **THEN** the shift SHALL be marked as Closed with a difference of zero

#### Scenario: Closing shift with over or short balance
- **WHEN** a cashier closes the shift with a closing balance different from the expected balance
- **THEN** the shift SHALL be marked as Closed with the calculated difference
- **THEN** the system SHALL record a closing adjustment transaction for the difference

#### Scenario: No open shift to close
- **WHEN** a cashier attempts to close a shift without an open shift
- **THEN** the system SHALL reject the request

### Requirement: Record cash movements
A cashier SHALL record pay-ins and pay-outs on the open shift.

#### Scenario: Record pay-in
- **WHEN** a cashier records a pay-in with a positive amount on an open shift
- **THEN** the system SHALL create a pay-in transaction and increase the expected balance

#### Scenario: Record pay-out
- **WHEN** a cashier records a pay-out with a positive amount on an open shift
- **THEN** the system SHALL create a withdrawal transaction and decrease the expected balance

#### Scenario: Cash movement without open shift
- **WHEN** a cashier records a pay-in or pay-out while no open shift exists
- **THEN** the system SHALL reject the request

#### Scenario: Cash movement with a non-positive amount
- **WHEN** a cashier records a pay-in or pay-out with an amount of zero or less
- **THEN** the system SHALL reject the request with a validation error

#### Scenario: Cash movement racing the shift close
- **WHEN** a pay-in or pay-out is recorded while the shift is closed or modified by a concurrent operation
- **THEN** the system SHALL reject the request with a concurrency validation error and no partial state SHALL be persisted

### Requirement: Track sales and voids against the shift
Sales and voids SHALL be reflected in the cashier's open shift.

#### Scenario: Sale is completed
- **WHEN** a sale is completed in the POS
- **THEN** the system SHALL create a sale transaction with the sale total and increase the expected balance

#### Scenario: Sale without open shift
- **WHEN** a sale is completed while the cashier has no open shift
- **THEN** the system SHALL reject the sale

#### Scenario: Sale is voided
- **WHEN** a sale is voided
- **THEN** the system SHALL create a void transaction with the sale total and decrease the expected balance

### Requirement: Query the current shift
A cashier SHALL view the current open shift with its transactions and totals.

#### Scenario: Open shift exists
- **WHEN** a cashier requests the current shift
- **THEN** the system SHALL return the open shift with transaction count, total sales, pay-ins, pay-outs, and voids

#### Scenario: No open shift
- **WHEN** a cashier requests the current shift and no open shift exists
- **THEN** the system SHALL return a not found response

### Requirement: Concurrent shift opening and closing
The system SHALL guarantee at most one open shift per cashier and SHALL prevent double-open and double-close of a shift, even under concurrent requests.

#### Scenario: Concurrent open requests
- **WHEN** two open-shift requests for the same cashier arrive at the same time
- **THEN** the system SHALL create exactly one open shift
- **THEN** the system SHALL reject the second request with a validation error

#### Scenario: Concurrent close requests
- **WHEN** two close-shift requests for the same shift arrive at the same time
- **THEN** the system SHALL close the shift exactly once
- **THEN** the system SHALL reject the second request

### Requirement: Atomic sale and cash transaction recording
A cash sale and its cash-shift transaction SHALL be recorded atomically so a sale is never persisted without its corresponding transaction.

#### Scenario: Cash sale with open shift
- **WHEN** a cash sale is completed while the cashier has an open shift
- **THEN** the system SHALL persist the sale and its sale transaction in a single atomic operation
- **THEN** the sale SHALL NOT be persisted if the transaction recording fails

#### Scenario: Shift closes while a cash sale is being recorded
- **WHEN** a cash sale is being recorded but the cashier's shift closes concurrently
- **THEN** the system SHALL reject the sale without persisting any partial state

### Requirement: Void attribution to originating shift
Void transactions SHALL be recorded against the shift that recorded the original sale when that shift is still open; otherwise the void SHALL be absorbed by the cashier's current open shift, and rejected only when no shift is open.

#### Scenario: Void while the originating shift is open
- **WHEN** a sale made on the current open shift is voided
- **THEN** the system SHALL record the void transaction on that shift and decrease its expected balance

#### Scenario: Void after the originating shift is closed and a different shift is open
- **WHEN** a sale recorded on a closed shift is voided while a different shift is open
- **THEN** the system SHALL record the void transaction on the current open shift and decrease its expected balance
- **THEN** the closed shift SHALL remain unchanged

#### Scenario: Void after the originating shift is closed with no open shift
- **WHEN** a sale recorded on a closed shift is voided and the cashier has no open shift
- **THEN** the system SHALL reject the void with a validation error instead of silently dropping it

### Requirement: Non-negative opening and closing balances
The system SHALL reject negative opening and closing balances server-side.

#### Scenario: Negative opening balance
- **WHEN** a cashier attempts to open a shift with a negative opening balance
- **THEN** the system SHALL reject the request with a validation error

#### Scenario: Negative closing balance
- **WHEN** a cashier attempts to close a shift with a negative declared balance
- **THEN** the system SHALL reject the request with a validation error

### Requirement: Shift history for managers
Managers SHALL view shift history with filters and pagination.

#### Scenario: Filter and paginate shifts
- **WHEN** a manager requests shift history with optional cashier and date range filters and pagination
- **THEN** the system SHALL return the matching shifts with pagination metadata

#### Scenario: Request detailed shift report
- **WHEN** a manager requests the report for a specific shift
- **THEN** the system SHALL return the shift summary, totals (sales, card and cash payments, pay-ins, pay-outs, voids) and the transaction list

#### Scenario: Out-of-range pagination parameters
- **WHEN** a manager requests shift history with a page below one or a page size outside the supported range
- **THEN** the system SHALL clamp the parameters to valid bounds and return the matching page

### Requirement: Cash operation authorization
Cash operations SHALL be restricted to authorized roles. Shift data access SHALL be scoped to the caller's store.

#### Scenario: Cashier or manager operates the register
- **WHEN** a cashier or manager opens, closes, or records movements on a shift
- **THEN** the operation SHALL be allowed

#### Scenario: Cashier accesses their own shift report
- **WHEN** a cashier requests the report of a shift they own
- **THEN** the system SHALL allow the request

#### Scenario: Manager accesses any shift report in their store
- **WHEN** a manager requests the report of a shift in their store
- **THEN** the system SHALL allow the request

#### Scenario: Manager-only shift history
- **WHEN** a non-manager requests shift history
- **THEN** the system SHALL deny the request

#### Scenario: Cashier requests another cashier's report
- **WHEN** a cashier requests the report of a shift they do not own
- **THEN** the system SHALL deny the request

#### Scenario: Cross-store shift access
- **WHEN** a user requests shift history or a report for a shift in a store other than their own
- **THEN** the system SHALL deny the request


### Requirement: Reconciliation status of closed shifts
Every closed cash shift SHALL have a reconciliation status of `Pending`, `Approved`, or `Adjusted`. A shift closed with a zero difference SHALL be automatically `Approved`; a shift closed with a non-zero difference SHALL start as `Pending`.

#### Scenario: Shift closed with matching balance
- **WHEN** a cashier closes a shift with a declared closing balance equal to the expected balance (difference of zero)
- **THEN** the shift's reconciliation status SHALL be `Approved` immediately, without any manual action

#### Scenario: Shift closed with a difference
- **WHEN** a cashier closes a shift with a declared closing balance different from the expected balance
- **THEN** the shift's reconciliation status SHALL be `Pending`

### Requirement: Manager approves a pending shift
A manager SHALL be able to approve a pending shift without changing any amounts. Approving sets the reconciliation status to `Approved` and records who approved and when.

#### Scenario: Manager approves a pending shift
- **WHEN** a manager other than the cashier who closed the shift approves it
- **THEN** the shift's reconciliation status SHALL become `Approved`
- **THEN** no amounts or transactions SHALL change
- **THEN** the system SHALL record the approver and approval timestamp

#### Scenario: Approving an already reconciled shift
- **WHEN** a manager attempts to approve a shift that is not `Pending`
- **THEN** the system SHALL reject the request

#### Scenario: Approving a shift modified concurrently
- **WHEN** an approve or adjust request hits a shift already modified by a concurrent operation
- **THEN** the system SHALL reject the request with a concurrency validation error

### Requirement: Manager adjusts a pending shift's declared amount
A manager SHALL be able to correct the declared closing balance of a pending shift. The correction SHALL reverse the original closing adjustment transaction with an inverse transaction, record a new adjustment transaction for the corrected difference, update the shift's difference, and return the shift to `Pending` until another manager approves it.

#### Scenario: Manager adjusts the declared closing balance
- **WHEN** a manager other than the closer adjusts the declared closing balance of a `Pending` shift with a valid non-negative amount
- **THEN** the system SHALL record an inverse transaction that reverses the original closing adjustment transaction
- **THEN** the system SHALL record a new adjustment transaction for the corrected overage/shortage
- **THEN** the shift's closing balance and difference SHALL reflect the corrected amount
- **THEN** the shift's reconciliation status SHALL return to `Pending`
- **THEN** the system SHALL record who adjusted and when, plus the adjustment note

#### Scenario: Adjusting with an invalid amount
- **WHEN** a manager attempts to adjust a shift with a negative declared closing balance
- **THEN** the system SHALL reject the request

#### Scenario: Adjusting a shift that is not pending
- **WHEN** a manager attempts to adjust a shift that is not `Pending`
- **THEN** the system SHALL reject the request

### Requirement: Separation of duties in reconciliation
The user who closed a shift SHALL NOT be able to approve or adjust that same shift when the store's `RequireIndependentApprover` setting is enabled (the default). When the setting is disabled, a Manager SHALL be able to approve or adjust a shift they closed themselves; non-managers SHALL NOT approve or adjust any shift regardless of the setting.

#### Scenario: Closer attempts to approve their own shift
- **WHEN** the store's `RequireIndependentApprover` setting is enabled and the user who closed a shift attempts to approve it
- **THEN** the system SHALL deny the request even if they hold the manager role

#### Scenario: Closer attempts to adjust their own shift
- **WHEN** the store's `RequireIndependentApprover` setting is enabled and the user who closed a shift attempts to adjust it
- **THEN** the system SHALL deny the request even if they hold the manager role

#### Scenario: Manager approves their own shift with separation disabled
- **WHEN** the store's `RequireIndependentApprover` setting is disabled and a Manager who closed a shift attempts to approve it
- **THEN** the system SHALL allow the request

#### Scenario: Manager adjusts their own shift with separation disabled
- **WHEN** the store's `RequireIndependentApprover` setting is disabled and a Manager who closed a shift attempts to adjust it
- **THEN** the system SHALL allow the request

#### Scenario: Cashier attempts to approve or adjust a shift
- **WHEN** a non-Manager attempts to approve or adjust a shift, regardless of the store's `RequireIndependentApprover` setting
- **THEN** the system SHALL deny the request

### Requirement: Manager view of shifts pending reconciliation
Managers SHALL be able to list closed shifts of their store whose reconciliation is pending, including the difference and reconciliation details needed to decide whether to approve or adjust.

#### Scenario: Listing pending shifts
- **WHEN** a manager requests the list of shifts pending reconciliation for their store
- **THEN** the system SHALL return the closed shifts with a `Pending` status, including expected balance, declared closing balance, difference, cashier name, and close timestamp

#### Scenario: Viewing reconciliation details of a shift
- **WHEN** a manager requests the report of a closed shift
- **THEN** the report SHALL include the shift's reconciliation status and, when present, who approved/adjusted and when

### Requirement: Reconciliation authorization
Reconciliation operations SHALL be restricted to managers and scoped to the caller's store. Cashiers SHALL NOT be able to approve, adjust, or list shifts pending reconciliation.

#### Scenario: Cashier attempts a reconciliation operation
- **WHEN** a non-manager requests to approve, adjust, or list shifts pending reconciliation
- **THEN** the system SHALL deny the request

#### Scenario: Cross-store reconciliation attempt
- **WHEN** a manager attempts to approve or adjust a shift belonging to another store
- **THEN** the system SHALL deny the request

### Verification checklist

- [ ] Open cash shift — scenarios below stay green
- [ ] Close cash shift — scenarios below stay green
- [ ] Record cash movements — scenarios below stay green
- [ ] Track sales and voids against the shift — scenarios below stay green
- [ ] Query the current shift — scenarios below stay green
- [ ] Concurrent shift opening and closing — scenarios below stay green
- [ ] Atomic sale and cash transaction recording — scenarios below stay green
- [ ] Void attribution to originating shift — scenarios below stay green
- [ ] Non-negative opening and closing balances — scenarios below stay green
- [ ] Shift history for managers — scenarios below stay green
- [ ] Cash operation authorization — scenarios below stay green
- [ ] Reconciliation status of closed shifts — scenarios below stay green
- [ ] Manager approves a pending shift — scenarios below stay green
- [ ] Manager adjusts a pending shift's declared amount — scenarios below stay green
- [ ] Separation of duties in reconciliation — scenarios below stay green
- [ ] Manager view of shifts pending reconciliation — scenarios below stay green
- [ ] Reconciliation authorization — scenarios below stay green

