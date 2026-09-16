---
spec_id: storefront-order-rate-limiting-122
title: Storefront Order Rate Limiting
status: implemented
created: 2026-09-16
---

# Spec: Storefront Order Rate Limiting (storefront-order-rate-limiting-122)

## Purpose

# Storefront Order Rate Limiting Specification

Rate limiting on the anonymous storefront order creation and payment-preference endpoints to prevent unauthenticated abuse (order flooding, stock pressure, MercadoPago preference spam), partitioned by client IP and — for payment-preference — by validated order token.

## Design

Migrated verbatim from `openspec/specs/storefront-order-rate-limiting/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-order-rate-limiting` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Storefront order creation rate limited
`POST /api/storefront/orders` SHALL be rate limited per client IP address to prevent unauthenticated order-creation abuse (stock pressure and orders-table flooding).

#### Scenario: Order creation rate limit applied per IP
- **WHEN** more than N order creation requests are made from the same client IP within the configured window
- **THEN** the next request SHALL receive a `429 Too Many Requests` response

#### Scenario: Rate limited order creation response includes Retry-After
- **WHEN** an order creation request is rate limited
- **THEN** the response SHALL include a `Retry-After` header with the remaining seconds
- **AND** the response body SHALL contain an `error` message consistent with the existing rate-limit rejection body

#### Scenario: Order creation rate limit reads config
- **WHEN** the application starts
- **THEN** the order creation limits SHALL be read from the `RateLimiting:Order` configuration section
- **AND** they SHALL default to 10 requests per minute if not configured

#### Scenario: Order creation limit resets after window
- **WHEN** the configured window has elapsed since the earliest limited request
- **THEN** the counter SHALL reset for that client IP
- **AND** subsequent order creation requests SHALL be processed normally

#### Scenario: Invalid requests count toward the limit
- **WHEN** order creation requests fail validation (e.g., unknown subdomain) or model binding
- **THEN** those requests SHALL still count toward the rate limit
- **AND** an attacker SHALL NOT be able to bypass the limit by sending malformed payloads

### Requirement: Storefront payment preference rate limited per order token
`POST /api/storefront/orders/{orderId}/payment-preference` on the storefront SHALL be rate limited, partitioned by the validated order token when one is presented, falling back to the client IP otherwise.

#### Scenario: Valid token partitions independently of IP
- **WHEN** payment-preference requests present a valid order token
- **THEN** the rate-limit partition SHALL be keyed on that token identity
- **AND** legitimate buyers sharing a NAT/egress IP SHALL NOT be blocked by each other's requests

#### Scenario: No valid token falls back to client IP
- **WHEN** payment-preference requests arrive without a valid order token
- **THEN** the rate-limit partition SHALL be keyed on the client IP
- **AND** the requests SHALL be rejected with `400` by the endpoint's token validation regardless of rate-limit outcome

#### Scenario: Combined limit applies
- **WHEN** either the token-partitioned limit or the IP-partitioned limit is exhausted
- **THEN** further payment-preference requests SHALL receive `429 Too Many Requests` with a `Retry-After` header

### Verification checklist

- [ ] Storefront order creation rate limited — scenarios below stay green
- [ ] Storefront payment preference rate limited per order token — scenarios below stay green

