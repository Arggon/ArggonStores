---
spec_id: storefront-payment-return-123
title: Storefront Payment Return
status: implemented
created: 2026-09-16
---

# Spec: Storefront Payment Return (storefront-payment-return-123)

## Purpose

After paying on the gateway, the shopper lands back on the storefront with return parameters in the URL. The return must surface the order's outcome exactly once, survive refreshes and in-app navigations without re-processing, and never leave gateway parameters polluting the address bar. This capability covers the detection of the exact (`orderId`, `paymentStatus`) query-parameter pair, the once-per-return guard, the URL cleanup, and the resolution of the authoritative order status from the saved order token.

## Synopsis

The storefront enters the payment-return state only when the URL carries both the exact `orderId` and `paymentStatus` query-parameter keys; the pair is evaluated on the initial load and on every SPA navigation that changes them. Detection consults the saved `order_token_{orderId}` localStorage entry and, when present, fetches the authoritative order status to overwrite the query-string status. After processing, `orderId` and `paymentStatus` are removed from the URL with replace-state semantics (no new history entry) while all other parameters are preserved. The exact processed pair is remembered so re-renders, the cleanup navigation, and refreshes never re-trigger the flow. On the confirmation screen, a successful payment-preference response navigates the browser to the gateway `init_point` link, and only a failed or link-less preference shows a recoverable payment error with a "Pagar Ahora" retry.

## Acceptance criteria

### Requirement: Payment return detection from query parameters
The storefront SHALL detect a payment return only when the URL contains the exact query parameter keys `orderId` and `paymentStatus`. Lookalike keys (e.g. `foo_orderId`) SHALL NOT trigger the payment-return flow.

#### Scenario: Valid payment return parameters
- **WHEN** the shopper lands on the storefront with `?orderId=abc-123&paymentStatus=approved`
- **THEN** the storefront enters the payment-return state with order id `abc-123` and status `approved`

#### Scenario: Lookalike parameter key does not match
- **WHEN** the shopper lands on the storefront with `?foo_orderId=abc-123`
- **THEN** the storefront does NOT enter the payment-return state

### Requirement: Payment return URL cleanup
After the storefront processes a payment return, it SHALL remove the `orderId` and `paymentStatus` parameters from the browser URL without adding a new history entry, preserving all other query parameters.

#### Scenario: URL is cleaned after processing
- **WHEN** the storefront processes a payment return from `?orderId=abc-123&paymentStatus=approved`
- **THEN** the browser URL no longer contains `orderId` or `paymentStatus`

#### Scenario: Other query parameters are preserved
- **WHEN** the storefront processes a payment return from `?orderId=abc-123&paymentStatus=approved&page=2`
- **THEN** the browser URL retains `page=2` after cleanup

### Requirement: Refresh does not re-trigger payment return
Refreshing the storefront page after a payment return has been processed SHALL NOT re-trigger the payment-return logic.

#### Scenario: Refresh after processed return
- **WHEN** the shopper refreshes the page after a payment return was processed
- **THEN** the storefront loads normally without entering the payment-return state
### Requirement: Payment redirect uses the returned gateway link
When the storefront requests a payment preference for an order and the API responds successfully with a gateway checkout link (`init_point`), the storefront SHALL navigate the browser to that link. The storefront MUST NOT report a payment-link error when the preference response succeeded and contains a usable link.

#### Scenario: Successful preference creation redirects to the gateway
- **WHEN** the shopper confirms an order and the payment preference call returns HTTP 200 with a checkout link
- **THEN** the storefront navigates the browser to that checkout link

#### Scenario: Pay-now retry on the confirmation screen
- **WHEN** the shopper presses "Pagar Ahora" on the order confirmation screen and the payment preference call returns a checkout link
- **THEN** the storefront navigates the browser to that checkout link

#### Scenario: Preference failure still shows a recoverable confirmation
- **WHEN** the payment preference call fails while the order was created
- **THEN** the storefront shows the order confirmation with a payment-link error and the shopper can retry the payment

### Requirement: Payment return detection on every navigation
The storefront SHALL evaluate the payment-return query parameters on every navigation to the storefront route, including in-app (SPA) navigations, not only on the initial full-page load.

#### Scenario: SPA navigation carrying return parameters
- **WHEN** the shopper navigates within the app to the storefront URL with `?orderId=abc-123&paymentStatus=approved`
- **THEN** the storefront enters the payment-return state with order id `abc-123` and status `approved`

### Requirement: Order status resolution failure does not block the return
When the order-status fetch during a payment return fails, or the `orderId` is not a valid GUID, or no order token is saved, the storefront SHALL still enter the payment-return state with the query-string status and SHALL still clean the URL; the failure SHALL be logged as a warning and SHALL NOT surface an error to the shopper.

#### Scenario: Order status fetch fails
- **WHEN** the storefront processes a payment return and the order-status request fails
- **THEN** the payment-return state keeps the query-string `paymentStatus` and the URL cleanup still happens, with the failure logged as a warning

#### Scenario: Non-GUID order id
- **WHEN** the storefront processes a payment return whose `orderId` is not a valid GUID
- **THEN** the storefront enters the payment-return state with the query-string status and cleans the URL without attempting an order-status request

### Verification checklist

- [ ] Payment return detection from query parameters — scenarios below stay green
- [ ] Payment return URL cleanup — scenarios below stay green
- [ ] Refresh does not re-trigger payment return — scenarios below stay green
- [ ] Payment redirect uses the returned gateway link — scenarios below stay green
- [ ] Payment return detection on every navigation — scenarios below stay green
- [ ] Order status resolution failure does not block the return — scenarios below stay green

