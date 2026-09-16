---
spec_id: pos-checkout-payment-073
title: POS Checkout Payment
status: implemented
created: 2026-09-16
---

# Spec: POS Checkout Payment (pos-checkout-payment-073)

## Purpose

# pos-checkout-payment

Defines the guided POS checkout payment flow: a single modal that walks the cashier through payment-method selection and, for cash, a currency-prefixed money input with live change calculation, autofocus, and Enter-to-confirm before the sale is submitted.

## Design

Migrated verbatim from `openspec/specs/pos-checkout-payment/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`pos-checkout-payment` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Guided payment flow in a single modal

The POS checkout SHALL present payment as a guided, multi-step flow contained within a single modal, initiated by the "Pagar" (pay) action. The cashier SHALL first select a payment method, and the modal SHALL advance to a method-specific step. The flow SHALL be: cart → select payment method → (cash) enter amount → validate → pay.

#### Scenario: Opening the payment flow
- **WHEN** the cart has at least one item and the cashier activates "Pagar"
- **THEN** a payment modal opens at the payment-method selection step

#### Scenario: Empty cart cannot pay
- **WHEN** the cart is empty
- **THEN** the "Pagar" action is disabled and no payment flow opens

#### Scenario: Escaping the flow
- **WHEN** the cashier presses Escape while the payment modal is open
- **THEN** the modal closes and the checkout returns to the cart state

### Requirement: Payment method selection

The modal SHALL offer Efectivo (cash) and Tarjeta (MercadoPago card) as payment methods. Tarjeta SHALL only be offered when the MercadoPago provider is enabled. Selecting Tarjeta SHALL render the existing MercadoPago payment flow unchanged. Selecting Efectivo SHALL advance to the cash step. The method the cashier selects SHALL be recorded on the created sale: Efectivo records Cash, and a completed Tarjeta charge records Card.

#### Scenario: Selecting card
- **WHEN** the MercadoPago provider is enabled and the cashier selects Tarjeta
- **THEN** the modal shows the MercadoPago payment flow and does not present the cash amount input

#### Scenario: Selecting cash
- **WHEN** the cashier selects Efectivo
- **THEN** the modal advances to the cash amount entry step

#### Scenario: Card option hidden when MercadoPago disabled
- **WHEN** the MercadoPago provider is disabled and the cashier opens the payment-method selection step
- **THEN** only Efectivo (cash) is offered and Tarjeta (MercadoPago) is not presented

#### Scenario: Selected card method is recorded on the sale
- **WHEN** a Tarjeta charge completes successfully through the modal
- **THEN** the created sale is recorded with Card as its payment method

#### Scenario: Selected cash method is recorded on the sale
- **WHEN** a sale is confirmed from the Efectivo step
- **THEN** the created sale is recorded with Cash as its payment method

### Requirement: Confirmation shows the payment method to record

The confirmation step of each method-specific flow SHALL show which payment method will be recorded for the sale, so the cashier can verify it before submitting.

#### Scenario: Cash confirmation shows Efectivo
- **WHEN** the cashier is at the cash amount entry step
- **THEN** the confirmation action indicates the sale will be recorded as Efectivo

#### Scenario: Card confirmation shows Tarjeta
- **WHEN** the card payment flow is presented in the modal
- **THEN** the confirmation action indicates the sale will be recorded as Tarjeta

### Requirement: Cash amount entry

When Efectivo is selected, the modal SHALL show a money input field suitable for decimal currency amounts, accepting typed input. The cashier SHALL enter the cash received. The modal SHALL display, live, the amount received and the change due, computing change as received minus total.

#### Scenario: Displaying change while typing
- **WHEN** the cashier types an amount greater than the total
- **THEN** the modal shows both the received amount and the positive change due

### Requirement: Currency prefix on cash input

The cash amount input SHALL show a currency symbol ("$") to the left of its text area. The entered amount SHALL NOT be overlaid onto the prefix; the prefix SHALL remain visible and separate from the typed value.

#### Scenario: Prefix is visible but separate
- **WHEN** the cash step is displayed
- **THEN** the "$" prefix is shown at the left edge of the input and the entered digits do not overlap it

### Requirement: Autofocus cash input

When the Efectivo step is shown, the cash amount input SHALL receive keyboard focus automatically so the cashier can type without clicking the field.

#### Scenario: Input focused on cash step
- **WHEN** the cashier selects Efectivo and the cash step renders
- **THEN** the cash amount input is focused and ready to accept keystrokes

### Requirement: Enter confirms cash payment

Pressing the Enter key while the cash amount input is focused SHALL confirm the cash sale when the received amount is greater than or equal to the total. When the amount is insufficient, Enter SHALL be ignored and no sale is submitted.

#### Scenario: Enter confirms with sufficient amount
- **WHEN** the cashier presses Enter and the amount is greater than or equal to the total
- **THEN** the cash sale is submitted

#### Scenario: Enter ignored when insufficient
- **WHEN** the cashier presses Enter and the amount is below the total
- **THEN** no sale is submitted and the insufficient indication remains

### Requirement: Cash sale confirmation

The modal SHALL only allow confirming a cash sale when the received amount is greater than or equal to the total. The confirmation action SHALL be disabled otherwise. On confirmation, the sale SHALL be submitted and, on success, the modal SHALL close, the cart SHALL clear, and the completed sale SHALL be shown.

#### Scenario: Confirmation enabled when sufficient
- **WHEN** the cashier enters an amount greater than or equal to the total
- **THEN** the "Completar Venta" action is enabled and the change due (or zero) is shown

#### Scenario: Confirmation blocked when insufficient
- **WHEN** the cashier enters an amount below the total
- **THEN** the change shows "Insuficiente" and "Completar Venta" remains disabled

#### Scenario: Confirming completes the sale
- **WHEN** the cashier confirms with a sufficient amount
- **THEN** the sale is created, the modal closes, the cart clears, and the completed sale is shown

### Requirement: Cashier can cancel cash step

The cash step SHALL allow the cashier to cancel and return to the checkout without creating a sale.

#### Scenario: Cancelling cash entry
- **WHEN** the cashier cancels from the Efectivo step
- **THEN** the modal closes and no sale is created

### Requirement: Card payment is rendered by a dedicated child component

The checkout page SHALL render the card (MercadoPago) payment flow through a dedicated child component that communicates with the checkout page via component parameters and callbacks. The card payment behavior SHALL be unchanged: the flow only appears when MercadoPago is enabled, records Card as the payment method on success, and resolves the payment submission on completion or failure.

#### Scenario: Card flow renders inside the checkout

- **WHEN** MercadoPago is enabled and the cashier selects Tarjeta
- **THEN** the card payment child component renders the same MercadoPago flow as before, with identical visible behavior

#### Scenario: Payment result returns to the checkout

- **WHEN** the card payment child component completes or fails a charge
- **THEN** the checkout page is notified through a callback and clears the cart and shows the result exactly as before

#### Scenario: Checkout page no longer owns card orchestration

- **WHEN** inspecting the checkout code-behind
- **THEN** MercadoPago submission and JS-resolution logic are not present in the page; they live in the card payment component or the facade

### Verification checklist

- [ ] Guided payment flow in a single modal — scenarios below stay green
- [ ] Payment method selection — scenarios below stay green
- [ ] Confirmation shows the payment method to record — scenarios below stay green
- [ ] Cash amount entry — scenarios below stay green
- [ ] Currency prefix on cash input — scenarios below stay green
- [ ] Autofocus cash input — scenarios below stay green
- [ ] Enter confirms cash payment — scenarios below stay green
- [ ] Cash sale confirmation — scenarios below stay green
- [ ] Cashier can cancel cash step — scenarios below stay green
- [ ] Card payment is rendered by a dedicated child component — scenarios below stay green

