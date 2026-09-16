---
spec_id: checkout-facade-030
title: Checkout Facade
status: implemented
created: 2026-09-16
---

# Spec: Checkout Facade (checkout-facade-030)

## Purpose

The POS checkout page used to orchestrate sale creation, cart clearing, shift refresh, and receipt previews across several injected services, each call site re-mapping sale lines and drifting independently. This capability scopes the POS checkout orchestration service: completing cash sales, processing card payments, generating receipt previews, and retrieving the current cash shift as cohesive operations behind a single `ICheckoutFacade` interface, with one sale-line mapping source and no duplication of cache invalidation or broadcast concerns. Boundary: this is the POS cashier flow; the storefront shopper checkout is owned by `spec-customer-checkout-042`. Invariant: facade operations return result objects (not exceptions), and persistence side effects (cache invalidation, stock broadcast) stay in the sale service.

## Synopsis

The POS checkout page delegates cash-sale completion, card-payment processing, receipt preview, and current-shift retrieval to a single `ICheckoutFacade` with checkout-specific operations only. The facade is the single source of sale-line request mapping for all four operations; the page builds none itself. Cash and card sales clear the cart only after the sale succeeds, and the cash path refreshes the current shift afterwards. The facade delegates persistence to the sale service, which remains the sole owner of cache invalidation and stock broadcast. Every operation returns a result object carrying success, display data, and an error message instead of throwing.

## Acceptance criteria

### Requirement: Checkout orchestration behind a single facade

The POS checkout page SHALL delegate sale completion, card payment processing, receipt preview, and current-shift retrieval to a single `ICheckoutFacade` service instead of orchestrating these operations across multiple injected services. The facade interface SHALL expose checkout-specific operations only.

#### Scenario: Cash sale completes through the facade

- **WHEN** the cashier confirms a cash sale
- **THEN** the checkout calls one facade operation that creates the sale, clears the cart, and refreshes the current shift in that order

#### Scenario: Card payment is processed through the facade

- **WHEN** a card payment charge completes
- **THEN** the facade processes the card payment and reports whether the payment submission should be resolved

#### Scenario: Receipt preview is requested through the facade

- **WHEN** the cashier requests a receipt preview
- **THEN** the facade produces the preview without the page building sale-line requests itself

### Requirement: Single source of sale-line mapping

Sale-line request construction for checkout operations SHALL exist in exactly one place — the checkout facade. The checkout page MUST NOT contain duplicated sale-line request mapping.

#### Scenario: Mapping is not duplicated

- **WHEN** a cash sale, card payment, or receipt preview is prepared
- **THEN** all sale-line requests are built by the same facade logic

### Requirement: Facade keeps cache invalidation in the sale service

The checkout facade SHALL delegate sale persistence to the existing sale service, which remains the single point of sales/cash cache invalidation and stock-change broadcast. The facade MUST NOT duplicate cache invalidation or broadcast logic.

#### Scenario: Cache invalidation happens once per sale

- **WHEN** the facade completes a sale through the sale service
- **THEN** the sale service performs its existing cache invalidation and stock broadcast, and the facade performs none itself

#### Scenario: Cash sale fails and the cart is preserved

- **WHEN** the sale service fails to create the cash sale
- **THEN** the facade returns an unsuccessful result carrying the service's error message, and the cart is neither cleared nor re-synced

#### Scenario: Card payment declines without resolving the brick submit

- **WHEN** the card payment processing fails or reports an unsuccessful payment
- **THEN** the facade returns an unsuccessful result with `ShouldResolveSubmit = false` and the error message, and the cart remains intact

#### Scenario: Receipt preview generation returns no bytes

- **WHEN** the receipt-preview endpoint responds with an empty body
- **THEN** the facade returns an unsuccessful preview result with an error message and no preview sale

#### Scenario: Shift refresh fails after a successful cash sale

- **WHEN** the cash sale was created but the current-shift refresh errors
- **THEN** the sale result is still successful with the sale and receipt number, and the shift field is null

### Verification checklist

- [ ] Checkout orchestration behind a single facade — scenarios below stay green
- [ ] Single source of sale-line mapping — scenarios below stay green
- [ ] Facade keeps cache invalidation in the sale service — scenarios below stay green

