---
spec_id: orders-signalr-server-push-069
title: Orders Signalr Server Push
status: implemented
created: 2026-09-16
---

# Spec: Orders Signalr Server Push (orders-signalr-server-push-069)

## Purpose

# Orders SignalR Server Push Specification

Define how the POS application receives order changes via server push over SignalR instead of polling. A hub at `/hubs/orders` pushes an `OrderChanged` event when an order is created or changes state (including the async payment-webhook path); the Blazor POS client subscribes, re-rendering the pending orders sidebar only on relevant events, with reconnect/backoff, per-store isolation, and JWT-authenticated handshake.

## Design

Migrated verbatim from `openspec/specs/orders-signalr-server-push/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`orders-signalr-server-push` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Order changes pushed over SignalR

The system SHALL push order change notifications to connected POS clients over a SignalR hub at `/hubs/orders`. Clients MUST receive a push notification whenever an order is created or changes state, without issuing periodic polling requests.

#### Scenario: Order created

- **WHEN** a new order is created through the storefront checkout
- **THEN** the hub emits an order-changed event to the affected store's clients

#### Scenario: Order state changes

- **WHEN** an order changes state (paid, fulfilled, or cancelled) through the POS
- **THEN** the hub emits an order-changed event to the affected store's clients

#### Scenario: Order paid via webhook

- **WHEN** an order is marked paid asynchronously by the payment webhook processor
- **THEN** the hub emits an order-changed event to the affected store's clients

### Requirement: Order-changed event carries identity

The hub SHALL emit each order-changed event with the order identifier and its new status. The event MUST NOT carry the full order state, and the server MUST NOT assume which order statuses or fulfillment methods a given client displays.

#### Scenario: Event contains order id and status

- **WHEN** an order-changed event is emitted
- **THEN** the event includes the order id and the resulting status

### Requirement: Per-store event isolation

The hub SHALL deliver order-changed events only to clients belonging to the same store as the changed order. A client MUST NOT receive events for orders of other stores.

#### Scenario: Event scoped to the changed order's store

- **WHEN** an order in store A changes state
- **THEN** only clients whose session identifies store A receive the event, and clients of other stores do not

### Requirement: JWT-authenticated hub handshake

The hub SHALL require an authenticated connection using the same JWT access token used by the rest of the API. Connections without a valid token MUST be rejected.

#### Scenario: Connection with valid token

- **WHEN** a client connects to the hub presenting a valid access token
- **THEN** the connection is established and the client joins its store's group

#### Scenario: Connection without valid token

- **WHEN** a client attempts to connect without a valid access token
- **THEN** the connection is rejected

### Requirement: Events emitted only after successful mutation

The hub SHALL emit an order-changed event only when the underlying order mutation was persisted successfully. A mutation that fails or rolls back MUST NOT emit an event.

#### Scenario: Mutation succeeds

- **WHEN** an order mutation commits successfully
- **THEN** the hub emits the corresponding order-changed event

#### Scenario: Mutation fails

- **WHEN** an order mutation fails and is rolled back
- **THEN** no order-changed event is emitted for that mutation

### Requirement: Client pushes update the sidebar without polling

The POS client SHALL subscribe to the order hub and SHALL update the pending orders sidebar only when a relevant order-changed event arrives or a manual refresh is requested. The client MUST NOT issue periodic background requests while idle.

#### Scenario: No idle requests

- **WHEN** the sidebar is shown and no order changes occur
- **THEN** the client issues no pending-orders requests

#### Scenario: Relevant event triggers update

- **WHEN** an order-changed event arrives that can affect the displayed pending orders
- **THEN** the sidebar refreshes its list and re-renders

#### Scenario: Manual refresh still works

- **WHEN** the user triggers a manual refresh (e.g. after a pay/fulfill/cancel action)
- **THEN** the sidebar refreshes its list immediately

### Requirement: Reconnect with backoff and recovery

The client SHALL automatically reconnect to the hub when the connection is lost, applying backoff between attempts, and SHALL refresh the pending orders list after reconnecting to recover events missed while disconnected.

#### Scenario: Reconnect after interruption

- **WHEN** the hub connection is interrupted and the client reconnects
- **THEN** the client refreshes its pending orders list to recover any missed events

#### Scenario: Backoff between reconnect attempts

- **WHEN** the connection cannot be re-established immediately
- **THEN** the client waits with increasing delay between attempts, up to a bounded maximum

### Requirement: Push stops when unauthenticated

The client's hub subscription SHALL observe the authentication state and MUST disconnect when there is no active session, with no further events or requests until the user logs in again.

#### Scenario: Logout stops the subscription

- **WHEN** an authenticated user logs out
- **THEN** the client disconnects from the hub and receives no further events

#### Scenario: Login restarts the subscription

- **WHEN** a user logs in again after being logged out
- **THEN** the client connects to the hub, joins its store's group, and resumes receiving events

### Verification checklist

- [ ] Order changes pushed over SignalR — scenarios below stay green
- [ ] Order-changed event carries identity — scenarios below stay green
- [ ] Per-store event isolation — scenarios below stay green
- [ ] JWT-authenticated hub handshake — scenarios below stay green
- [ ] Events emitted only after successful mutation — scenarios below stay green
- [ ] Client pushes update the sidebar without polling — scenarios below stay green
- [ ] Reconnect with backoff and recovery — scenarios below stay green
- [ ] Push stops when unauthenticated — scenarios below stay green

