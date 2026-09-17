---
spec_id: pos-pending-orders-polling-077
title: POS Pending Orders Polling
status: implemented
created: 2026-09-16
---

# Spec: POS Pending Orders Polling (pos-pending-orders-polling-077)

## Purpose

Define how the POS application delivers pending e-commerce orders (Pickup +
PendingPayment, page 1, up to 10 items) to the sidebar: the data source is owned by an
application-level service outside the Blazor render tree (server push over SignalR,
with on-demand fetch), stops when unauthenticated, and is consumed by a passive view.
This eliminates the class of bugs where component-owned timers survive teardown
(issues #127/#128). Invariant: no Blazor component may own a timer or poll loop for
this data, and no order request may be issued without an active session.

*Migrated verbatim from `openspec/specs/pos-pending-orders-polling/spec.md` during the
OpenSpec → ArggonManager governance migration (2026-09-16); synopsis and error paths
rewritten per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

A single application-level adapter (`PendingOrdersHubAdapter`) keeps the authoritative
snapshot of pending orders, refreshed on hub push, on hub reconnection, and on explicit
refresh; components never fetch periodically. The adapter ref-counts subscribers so the
hub connection lives only while at least one subscriber is active, and it observes the
authentication state: connect on login, disconnect immediately on logout. The pending
orders sidebar subscribes passively and re-renders its list whenever the adapter raises
`OrdersChanged`; the POS layout renders the sidebar only when the user is
authenticated. An HTTP 401 from the orders endpoint stops the hub connection and marks
the adapter disconnected; it restarts only after a new login.

## Acceptance criteria

### Requirement: Pending-order data source owned by an application-level service

The system SHALL manage retrieval and updates of pending orders in an application-level service that is not part of the Blazor render tree, whether those updates come from server push or on-demand fetch. Components MUST NOT own timers or poll loops.

#### Scenario: Component teardown does not leave a poll loop behind

- **WHEN** a page or layout containing the pending orders sidebar is removed from the render tree
- **THEN** the data-source service continues to exist but is not tied to any component lifecycle

#### Scenario: No timer survives navigation to the login page

- **WHEN** an unauthenticated user is redirected from the POS layout to `/login`
- **THEN** the application issues no further `GET /api/storefront/orders` requests and no further hub events are consumed

#### Scenario: Hub connection follows subscriber count
- **WHEN** the last sidebar subscriber detaches (or the first one attaches)
- **THEN** the hub connection is stopped (respectively started) so no connection outlives its consumers

### Requirement: Data source stops when unauthenticated

The data-source service SHALL observe the authentication state and MUST stop consuming order updates when there is no active session, resuming only after a new login.

#### Scenario: User has no session on initial load

- **WHEN** the app starts at the POS route without an active session
- **THEN** the data-source service connects to nothing and issues no order requests, and the pending orders sidebar is not rendered

#### Scenario: User logs out while polling

- **WHEN** an authenticated user logs out while the data-source service is active
- **THEN** the service stops issuing requests and disconnects immediately, and restarts only after a new login

#### Scenario: User logs in after logout

- **WHEN** a user logs in again after being logged out
- **THEN** the pending orders sidebar is rendered and the service resumes receiving order updates

### Requirement: Data source stops on authorization failure

The data-source service SHALL stop consuming order updates when it receives an authorization failure, regardless of whether session termination is signaled through the authentication state change or through the API error response itself. Detection of this condition MUST NOT depend on exception types retired by the ApiException migration.

#### Scenario: Refresh receives authorization failure

- **WHEN** an order request fails with an HTTP 401 authorization error (detected as `ApiException` with `StatusCode` 401)
- **THEN** the data-source service stops the hub connection, marks itself disconnected, and restarts only after a new login

#### Scenario: Session expires during an active session

- **WHEN** the user's session expires while the data-source service is active and the API client triggers logout
- **THEN** the service stops consuming updates immediately, without waiting for further failed requests or applying backoff indefinitely

#### Scenario: Transient refresh failure keeps the last snapshot
- **WHEN** an order refresh fails with a non-authorization error (network failure, 5xx)
- **THEN** the failure is logged as a warning, the previously shown order list is kept, and no error is surfaced to the cashier

#### Scenario: Hub connection failure is recoverable
- **WHEN** the initial hub connection attempt throws
- **THEN** the failure is logged as a warning, the adapter marks itself disconnected, and the next subscriber attach or authentication change retries the connection

### Requirement: Sidebar renders polled data passively

The pending orders sidebar SHALL subscribe to data from the service and MUST NOT perform its own periodic fetching. It SHALL update its visible list whenever the service notifies that the data changed.

#### Scenario: New pending order appears

- **WHEN** the service receives an update containing a pending order not previously shown
- **THEN** the sidebar renders the new order without user interaction

#### Scenario: Manual refresh trigger

- **WHEN** the sidebar requests an immediate refresh
- **THEN** the service fetches fresh data and the sidebar updates its visible list

#### Scenario: Initial refresh fails
- **WHEN** the sidebar's initial refresh fails on first render
- **THEN** the sidebar records the load failure instead of rendering a stale or empty list as if it were current

#### Scenario: Order status update fails
- **WHEN** a cashier action to update an order status (pay, fulfill, cancel) fails
- **THEN** the failure is logged through the application logger, the sidebar list is left unchanged, and a visible error banner ("No se pudo actualizar el pedido — reintente") is shown in the sidebar (task-pos-surface-silent-failures-to-cashier)

### Requirement: POS layout guards the sidebar

The POS layout SHALL render the pending orders sidebar only when the user is authenticated, regardless of data-source service behavior.

#### Scenario: Unauthenticated render of POS layout

- **WHEN** the POS layout is initialized without an authenticated session
- **THEN** the sidebar is not part of the rendered tree

#### Scenario: Authentication becomes available

- **WHEN** authentication state changes from unauthenticated to authenticated while the POS layout is mounted
- **THEN** the sidebar is rendered into the layout

### Verification checklist

- [ ] Pending-order data source owned by an application-level service — scenarios below stay green
- [ ] Data source stops when unauthenticated — scenarios below stay green
- [ ] Data source stops on authorization failure — scenarios below stay green
- [ ] Sidebar renders polled data passively — scenarios below stay green
- [ ] POS layout guards the sidebar — scenarios below stay green
