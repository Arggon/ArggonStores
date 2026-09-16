---
spec_id: checkout-facade-030
title: Checkout Facade
status: implemented
created: 2026-09-16
---

# Spec: Checkout Facade (checkout-facade-030)

## Purpose

# checkout-facade Specification

Defines the POS checkout orchestration service: completing cash sales, processing card payments, generating receipt previews, and retrieving the current cash shift as cohesive operations behind a single interface, with one sale-line mapping source and no duplication of cache invalidation or broadcast concerns.

## Design

Migrated verbatim from `openspec/specs/checkout-facade/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`checkout-facade` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Verification checklist

- [ ] Checkout orchestration behind a single facade — scenarios below stay green
- [ ] Single source of sale-line mapping — scenarios below stay green
- [ ] Facade keeps cache invalidation in the sale service — scenarios below stay green

