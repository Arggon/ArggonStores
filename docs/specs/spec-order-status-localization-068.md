---
spec_id: order-status-localization-068
title: Order Status Localization
status: implemented
created: 2026-09-16
---

# Spec: Order Status Localization (order-status-localization-068)

## Purpose

# order-status-localization Specification

Ensure users never see raw backend status strings: every order and payment status shown in the UI renders as localized Spanish display text via a single shared mapping, with a safe fallback to the raw value for unknown statuses.

## Design

Migrated verbatim from `openspec/specs/order-status-localization/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`order-status-localization` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Localized order and payment status labels
The system SHALL render every order status and payment status value shown to users as Spanish display text, using a single shared mapping for all surfaces (order confirmation, admin order detail, customer order list). Known values SHALL map as: `Draft` → "Borrador", `PendingPayment` → "Pendiente de pago", `Paid` → "Pagada"/"Pagado", `Cancelled` → "Anulada", `Failed` → "Fallida"/"Fallido", `Fulfilled` → "Completada", `Pending` → "Pendiente", `Authorized` → "Autorizado", `Refunded` → "Reembolsado" (exact wording per design.md).

#### Scenario: Order confirmation renders localized order status
- **WHEN** the storefront order confirmation is displayed for an order with `Status = "PendingPayment"`
- **THEN** the status field shows "Pendiente de pago" and not the raw string

#### Scenario: Order confirmation renders localized payment status
- **WHEN** the storefront order confirmation is displayed for an order with `PaymentStatus = "Paid"`
- **THEN** the payment field shows the Spanish label and not "Paid"

#### Scenario: Admin order detail uses the same labels
- **WHEN** an admin opens an order in the Orders page
- **THEN** `Status` and `PaymentStatus` render with the same Spanish labels as the customer-facing surfaces

#### Scenario: My Orders uses the same labels
- **WHEN** a customer views their order list
- **THEN** each order's status renders with the same Spanish labels

### Requirement: Fallback for unknown status values
The system SHALL display the raw backend value when a status is not in the mapping, instead of rendering blank text or failing.

#### Scenario: Unknown status falls back to raw value
- **WHEN** a status value not present in the mapping is rendered (e.g. a future enum value)
- **THEN** the raw string is displayed as-is and the page renders without error

### Requirement: Localized status coverage is tested
The system SHALL include bUnit component tests verifying that each known status value renders its Spanish label and that unknown values fall back to the raw string.

#### Scenario: bUnit test per status value
- **WHEN** the bUnit test suite runs
- **THEN** every known `EcommerceOrderStatus` and `PaymentStatus` value asserts its localized text in rendered markup, and at least one test asserts the fallback behavior

### Verification checklist

- [ ] Localized order and payment status labels — scenarios below stay green
- [ ] Fallback for unknown status values — scenarios below stay green
- [ ] Localized status coverage is tested — scenarios below stay green

