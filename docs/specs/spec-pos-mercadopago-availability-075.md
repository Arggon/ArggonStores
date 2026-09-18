---
spec_id: pos-mercadopago-availability-075
title: POS MercadoPago Availability
status: implemented
created: 2026-09-16
---

# Spec: POS MercadoPago Availability (pos-mercadopago-availability-075)

## Purpose

Controls whether MercadoPago POS payments are available per store based on that
store's configured MercadoPago credentials, and defines the API, webhook,
health-check, and frontend behavior when the provider is disabled for a store.
Invariant: a missing-credentials store is operationally identical to a
deliberately-disabled store — cash POS keeps working and nothing MercadoPago-shaped
charges, creates preferences, or mutates orders. Store scoping of the credentials
themselves follows `store-isolation-109`.

*Migrated verbatim from `openspec/specs/pos-mercadopago-availability/spec.md` during the
OpenSpec → ArggonManager governance migration (2026-09-16); synopsis and error paths
rewritten per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

A store's MercadoPago integration is enabled exactly when that store has configured
MercadoPago credentials; there is no global toggle. When disabled, the API still boots
and serves the store, the readiness health check does not report the provider as
unhealthy for that reason, and card-payment, payment-preference, and webhook endpoints
answer `503 Service Unavailable` without touching any order payment status. The
configuration endpoint always answers `200` and reports `enabled` true or false with
the store's own public key when enabled, so the frontend can react. The POS frontend
asks for this configuration before showing the payment-method step and fails closed:
when the store is disabled or the configuration request fails, the Tarjeta option is
not offered and the MercadoPago SDK is not loaded.

## Acceptance criteria

### Requirement: MercadoPago availability determined by per-store credentials

The POS and storefront MercadoPago integration SHALL be available for a store only when that store has configured MercadoPago credentials. A store without credentials SHALL behave exactly as MercadoPago disabled: the API SHALL boot and operate normally, and cashiers SHALL NOT be able to pay by card through MercadoPago.

#### Scenario: Store without credentials is disabled

- **WHEN** a store has no configured MercadoPago credentials
- **THEN** the API starts successfully and the store's POS continues to work with cash payments

#### Scenario: Store with credentials is enabled

- **WHEN** a store has configured MercadoPago credentials
- **THEN** MercadoPago is available for that store
- **AND** the card option is offered to that store's cashiers

#### Scenario: Availability is per store

- **WHEN** store A has credentials and store B does not
- **THEN** store A is MercadoPago-enabled
- **AND** store B remains MercadoPago-disabled

### Requirement: POS card payment endpoints reject when the store is disabled

When a store has no MercadoPago credentials, that store's POS card-payment and payment-preference endpoints SHALL respond `503 Service Unavailable` and SHALL NOT charge cards, create preferences, or create sales through MercadoPago for that store.

#### Scenario: Card payment rejected when the store is disabled

- **WHEN** the API receives a card-payment request for a store without credentials
- **THEN** it responds 503 and no MercadoPago payment is created

#### Scenario: Payment preference rejected when the store is disabled

- **WHEN** the API receives a payment-preference request for a store without credentials
- **THEN** it responds 503 and no payment preference is returned

### Requirement: Payment configuration reports per-store state

The MercadoPago configuration endpoint SHALL report whether the requesting store is enabled and SHALL respond successfully when the store is disabled so the frontend can react. When enabled, it SHALL return the store's own public key.

#### Scenario: Configuration endpoint when the store is disabled

- **WHEN** the frontend requests the MercadoPago configuration for a store without credentials
- **THEN** the API responds 200 and the response indicates `enabled: false`

#### Scenario: Configuration endpoint when the store is enabled

- **WHEN** the frontend requests the MercadoPago configuration for a store with credentials
- **THEN** the API responds 200 and the response indicates `enabled: true` and includes that store's public key

#### Scenario: Storefront returns the store's own public key

- **WHEN** a storefront requests the public key for an order of a store
- **THEN** the storefront returns that store's public key
- **AND** no other store's public key is returned

### Requirement: Webhook notifications rejected when the owning store is disabled

When the store that owns a payment has no MercadoPago credentials, incoming webhook notifications for that store SHALL be answered with `503 Service Unavailable` and SHALL NOT change any order payment status.

#### Scenario: Webhook rejected when the owning store is disabled

- **WHEN** a MercadoPago webhook notification arrives for a store without credentials
- **THEN** the API responds 503 and no order payment status is updated

### Requirement: Health check reflects per-store disabled state

When a store has no MercadoPago credentials, the API readiness health check SHALL NOT report the provider as unhealthy or degraded because of that store.

#### Scenario: Readiness healthy when a store is disabled

- **WHEN** a store has no MercadoPago credentials and the readiness endpoint is requested
- **THEN** the readiness response is healthy and the MercadoPago entry does not fail because of missing credentials

### Requirement: POS UI hides card payment when the store is disabled

When the API reports the store as disabled, that store's POS checkout SHALL NOT offer "Tarjeta (MercadoPago)" as a payment method and SHALL NOT load the MercadoPago SDK. The availability check is performed by the card payment component (`CheckoutCardPayment.CheckAvailabilityAsync`) before the payment-method step is shown.

#### Scenario: Card option hidden when the store is disabled

- **WHEN** a cashier of a store without credentials opens the payment-method selection
- **THEN** only Efectivo (cash) is offered and the card step cannot be reached

#### Scenario: SDK not loaded when the store is disabled

- **WHEN** the store is disabled
- **THEN** the frontend does not load or mount the MercadoPago Payments SDK

#### Scenario: Availability check failure fails closed

- **WHEN** the MercadoPago configuration request throws (network/API failure)
- **THEN** the card option is disabled (logged as a warning), the cashier sees only Efectivo, and no exception reaches the visitor

### Verification checklist

- [ ] MercadoPago availability determined by per-store credentials — scenarios below stay green
- [ ] POS card payment endpoints reject when the store is disabled — scenarios below stay green
- [ ] Payment configuration reports per-store state — scenarios below stay green
- [ ] Webhook notifications rejected when the owning store is disabled — scenarios below stay green
- [ ] Health check reflects per-store disabled state — scenarios below stay green
- [ ] POS UI hides card payment when the store is disabled — scenarios below stay green
