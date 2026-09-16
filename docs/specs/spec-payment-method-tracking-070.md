---
spec_id: payment-method-tracking-070
title: Payment Method Tracking
status: implemented
created: 2026-09-16
---

# Spec: Payment Method Tracking (payment-method-tracking-070)

## Purpose

Distinguish every sale by its canonical payment method (Cash or Card), replacing the previous free-form string convention. Legacy sales are migrated as Cash. The method is visible on completed sales, receipts, and POS sales history for cashier and manager, and sales statistics include a per-method revenue and transaction-count breakdown.

## Synopsis

Every sale carries exactly one canonical payment method — Cash or Card — determined by the checkout flow that created it: POS cash sales record Cash, POS MercadoPago card charges record Card, and e-commerce orders paid through the order flow record Card. Sale creation requests with a payment method outside the fixed set are rejected with a domain validation error and no sale is created. Completed sales, receipts, and POS sales history display the actual method rather than a default; sales statistics report revenue and transaction count per method, summing to the period totals.

## Acceptance criteria

### Requirement: Every sale records a canonical payment method

Each sale SHALL carry exactly one payment method from a fixed set: Cash or Card. The payment method SHALL be determined by the checkout flow that created the sale — cash sales SHALL record Cash, and MercadoPago card charges SHALL record Card. Sales SHALL NOT accept free-form payment-method values.

#### Scenario: Cash sale is recorded as Cash
- **WHEN** a cashier completes a sale through the Efectivo flow
- **THEN** the sale is persisted with payment method Cash

#### Scenario: Card sale is recorded as Card
- **WHEN** a MercadoPago card charge completes successfully at the POS
- **THEN** the resulting sale is persisted with payment method Card

#### Scenario: Unknown payment methods are rejected
- **WHEN** a sale creation request carries a payment method outside the supported set
- **THEN** the request is rejected with a domain validation error naming the unsupported value and no sale is created

### Requirement: Legacy sales are migrated as Cash

All sales that existed before this capability SHALL report Cash as their payment method after migration. No historical sale SHALL remain without a payment method.

#### Scenario: Pre-existing sales report Cash
- **WHEN** a sale stored before the migration is retrieved after deployment
- **THEN** its payment method is reported as Cash

### Requirement: Payment method is visible on completed sales and receipts

When a sale is completed, both the cashier and the manager SHALL see the payment method used on the completed-sale confirmation, on the printed receipt, and in the POS sales history. The receipt SHALL print the actual method rather than defaulting to "Efectivo".

#### Scenario: Completed sale shows the method
- **WHEN** a sale is completed via any payment method
- **THEN** the confirmation view shows the method used (e.g., "Efectivo" or "Tarjeta")

#### Scenario: Receipt prints the real method
- **WHEN** a receipt is printed for a Card sale
- **THEN** the receipt shows "Tarjeta" instead of "Efectivo"

#### Scenario: Sales history shows the method per sale
- **WHEN** the cashier or manager opens the POS sales history
- **THEN** each listed sale displays its payment method

### Requirement: Sales statistics break down revenue by payment method

The sales statistics available to cashier and manager SHALL report total revenue and transaction count for each payment method over the queried period. The per-method figures SHALL sum to the overall totals for the same period.

#### Scenario: Stats include per-method breakdown
- **WHEN** sales statistics are requested for a period containing both cash and card sales
- **THEN** the response reports revenue and transaction count separately for Cash and Card

#### Scenario: Per-method totals are consistent with overall totals
- **WHEN** statistics cover a period with sales of multiple methods
- **THEN** the sum of the per-method revenues equals the overall reported revenue for that period

### Requirement: Payment-method stats test verifies seeded data deterministically
The `PaymentMethodTrackingTests` stats test SHALL seed its sales data relative to the stats query window (not at a hard-coded calendar day), so that the expected statistics match the seed on every day of the month.

#### Scenario: Stats test passes on days 1 through 14
- **WHEN** `StatsBreakdown_MatchesSeededData` runs on a day of month between 1 and 14
- **THEN** the seeded sales fall inside the stats window and the test reports 3 transactions (Cash 22.00, Card 11.00)

#### Scenario: Stats test passes on days 15 through month end
- **WHEN** `StatsBreakdown_MatchesSeededData` runs on a day of month between 15 and month end
- **THEN** the test passes with the same expected statistics as on early days

### Verification checklist

- [ ] Every sale records a canonical payment method — scenarios below stay green
- [ ] Legacy sales are migrated as Cash — scenarios below stay green
- [ ] Payment method is visible on completed sales and receipts — scenarios below stay green
- [ ] Sales statistics break down revenue by payment method — scenarios below stay green
- [ ] Payment-method stats test verifies seeded data deterministically — scenarios below stay green

