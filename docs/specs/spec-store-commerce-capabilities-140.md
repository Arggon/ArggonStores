---
spec_id: store-commerce-capabilities-140
title: Store Commerce Capabilities (delivery toggle + pay-now gating)
status: proposed
created: 2026-09-19
---

# Spec: Store Commerce Capabilities (store-commerce-capabilities-140)

## Purpose

Gives each store, from its own admin panel, control over which commerce
capabilities it offers online, and makes the storefront honor those choices.
Two capabilities are in scope: **delivery** (whether the storefront checkout
offers "Delivery" fulfillment) and **online MercadoPago payment** (whether the
order confirmation offers "Pagar Ahora"). Invariants:

- Toggles live per store in `StoreSettings`, shaped like the existing
  MercadoPago toggle (`store-mercadopago-credentials`, `pos-mercadopago-availability-075`).
- A missing settings row means every capability is enabled — the toggle only
  turns capabilities off, never silently changes existing stores' behavior.
- The public store payload exposes capability flags, and absent flags fail
  open in the UI (older cached payloads / older WASM keep the current
  behavior); the API keeps failing closed server-side.
- Disabling MercadoPago for a store keeps its orders creatable: the shopper
  gets the alternative path (order placed, payment coordinated with the
  seller), never a dead end.

Boundaries: the MercadoPago credential configuration itself (OAuth, manual
keys) is `store-mercadopago-credentials`; POS card availability is
`pos-mercadopago-availability-075`; the checkout form mechanics (prefill,
reveal, addresses) are `customer-checkout-042`.

## Synopsis

`StoreSettings` gains a `DeliveryEnabled` boolean (default `true`), managed by
the Manager through `PUT /api/stores/{id}/settings` next to the MercadoPago
toggle, and rendered as a switch in the store settings panel. `GET
/api/public/stores/{subdomain}` exposes `deliveryEnabled` and
`mercadoPagoEnabled` (both default `true` when unknown) so the storefront can
gate its UI: with delivery off, the checkout offers only "Retiro en tienda";
with MercadoPago off, the checkout skips the payment-preference call and the
confirmation hides "Pagar Ahora", telling the shopper the seller will
coordinate payment. Server-side, creating a Delivery order for a
delivery-disabled store is rejected, and the payment-preference endpoint
already fails closed through the per-store credential resolver.

## Acceptance criteria

### Requirement: Per-store delivery toggle in the admin panel
The system SHALL let a store Manager enable or disable delivery sales for
their store from the store settings panel, persisted in that store's settings
and isolated per store.

#### Scenario: Manager enables delivery
- **WHEN** a Manager of a store with delivery disabled saves the settings panel with the delivery switch on
- **THEN** the store's settings report `deliveryEnabled: true`

#### Scenario: Manager disables delivery
- **WHEN** a Manager of a store with delivery enabled saves the settings panel with the delivery switch off
- **THEN** the store's settings report `deliveryEnabled: false`

#### Scenario: Defaults keep delivery on
- **WHEN** a store has a settings row created before the delivery toggle existed, or no settings row at all
- **THEN** the store reports `deliveryEnabled: true`

#### Scenario: Toggles are per store
- **WHEN** store A disables delivery and store B keeps it enabled
- **THEN** store B's storefront checkout still offers Delivery and store A's does not

#### Scenario: Update without the field leaves delivery unchanged
- **WHEN** a settings update request omits the delivery field
- **THEN** the stored delivery value is unchanged

### Requirement: Public store payload exposes commerce capabilities
The public store payload SHALL expose `deliveryEnabled` and
`mercadoPagoEnabled` for the requested store, so the storefront can react
without extra privileged calls.

#### Scenario: Public payload reflects the toggles
- **WHEN** the public store endpoint is requested for a store with delivery on and MercadoPago off
- **THEN** the payload reports `deliveryEnabled: true` and `mercadoPagoEnabled: false`

#### Scenario: Flags fail open when unknown
- **WHEN** a payload consumer receives no value for a capability flag (older cache, older client)
- **THEN** the flag is treated as enabled, matching the pre-toggle behavior

### Requirement: Storefront checkout hides delivery when the store disabled it
When a store has delivery disabled, that store's storefront checkout SHALL NOT
offer the Delivery fulfillment option: only "Retiro en tienda" is selectable,
no shipping-address fields are shown, and the created order is a Pickup order.

#### Scenario: Delivery option hidden when disabled
- **WHEN** a shopper opens the checkout of a store with delivery disabled
- **THEN** no Delivery option is offered and no shipping-address fields are shown

#### Scenario: Order is created as pickup
- **WHEN** the shopper confirms an order on a store with delivery disabled
- **THEN** the order is created with the Pickup fulfillment method

#### Scenario: Delivery still offered when enabled
- **WHEN** a shopper opens the checkout of a store with delivery enabled
- **THEN** the Delivery and Pickup options are offered as today

#### Scenario: API rejects delivery orders for delivery-disabled stores
- **WHEN** an order with the Delivery fulfillment method is submitted for a store with delivery disabled
- **THEN** the API rejects the order and no order is created

### Requirement: Storefront hides pay-now when MercadoPago is disabled for the store
When a store has MercadoPago disabled, that store's storefront SHALL NOT offer
the "Pagar Ahora" online payment: the checkout does not create a payment
preference, the confirmation hides the "Pagar Ahora" button, and the shopper
sees the alternative path (the seller coordinates payment).

#### Scenario: Pay-now hidden when MercadoPago is disabled
- **WHEN** a shopper places an order on a store with MercadoPago disabled
- **THEN** the confirmation shows no "Pagar Ahora" button and offers the pay-on-coordination path instead

#### Scenario: Payment preference is not requested
- **WHEN** the checkout of a MercadoPago-disabled store creates an order
- **THEN** no payment-preference request is issued for that order

#### Scenario: Pay-now still offered when MercadoPago is enabled
- **WHEN** a shopper places an order on a store with MercadoPago enabled
- **THEN** the confirmation offers "Pagar Ahora" as today

#### Scenario: Order creation itself is not blocked
- **WHEN** a shopper places an order on a store with MercadoPago disabled
- **THEN** the order is created successfully and the shopper sees the confirmation

### Verification checklist

- [ ] Per-store delivery toggle in the admin panel — scenarios below stay green
- [ ] Public store payload exposes commerce capabilities — scenarios below stay green
- [ ] Storefront checkout hides delivery when the store disabled it — scenarios below stay green
- [ ] Storefront hides pay-now when MercadoPago is disabled for the store — scenarios below stay green
