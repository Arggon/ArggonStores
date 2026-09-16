---
spec_id: pos-pending-orders-polling-077
title: POS Pending Orders Polling
status: implemented
created: 2026-09-16
---

# Spec: POS Pending Orders Polling (pos-pending-orders-polling-077)

## Purpose

Define how the POS application delivers pending e-commerce orders (Pickup + PendingPayment) to the sidebar: the data source is owned by an application-level service outside the Blazor render tree (server push over SignalR, replacing background polling), stops when unauthenticated, and is consumed by a passive view. Eliminates the class of bugs where component-owned timers survive teardown (issues #127/#128).

## Design

Migrated verbatim from `openspec/specs/pos-pending-orders-polling/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`pos-pending-orders-polling` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Polling owned by application-level service

The system SHALL manage retrieval and updates of pending orders in an application-level service that is not part of the Blazor render tree, whether those updates come from server push or on-demand fetch. Components MUST NOT own timers or poll loops.

#### Scenario: Component teardown does not leave a poll loop behind

- **WHEN** a page or layout containing the pending orders sidebar is removed from the render tree
- **THEN** the data-source service continues to exist but is not tied to any component lifecycle

#### Scenario: No timer survives navigation to the login page

- **WHEN** an unauthenticated user is redirected from the POS layout to `/login`
- **THEN** the application issues no further `GET /api/storefront/orders` requests and no further hub events are consumed

### Requirement: Polling stops when unauthenticated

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

### Requirement: Polling stops on authorization failure

The data-source service SHALL stop consuming order updates when it receives an authorization failure, regardless of whether session termination is signaled through the authentication state change or through the API error response itself. Detection of this condition MUST NOT depend on exception types retired by the ApiException migration.

#### Scenario: Poll receives authorization failure

- **WHEN** an order request or hub connection fails with an HTTP 401 authorization error
- **THEN** the data-source service stops consuming updates and restarts only after a new login

#### Scenario: Session expires during an active poll

- **WHEN** the user's session expires while the data-source service is active and the API client triggers logout
- **THEN** the service stops consuming updates immediately, without waiting for further failed requests or applying backoff indefinitely

### Requirement: Sidebar renders polled data passively

The pending orders sidebar SHALL subscribe to data from the service and MUST NOT perform its own periodic fetching. It SHALL update its visible list whenever the service notifies that the data changed.

#### Scenario: New pending order appears

- **WHEN** the service receives an update containing a pending order not previously shown
- **THEN** the sidebar renders the new order without user interaction

#### Scenario: Manual refresh trigger

- **WHEN** the sidebar requests an immediate refresh
- **THEN** the service fetches fresh data and the sidebar updates its visible list

### Requirement: POS layout guards the sidebar

The POS layout SHALL render the pending orders sidebar only when the user is authenticated, regardless of polling service behavior.

#### Scenario: Unauthenticated render of POS layout

- **WHEN** the POS layout is initialized without an authenticated session
- **THEN** the sidebar is not part of the rendered tree

#### Scenario: Authentication becomes available

- **WHEN** authentication state changes from unauthenticated to authenticated while the POS layout is mounted
- **THEN** the sidebar is rendered into the layout

### Verification checklist

- [ ] Polling owned by application-level service — scenarios below stay green
- [ ] Polling stops when unauthenticated — scenarios below stay green
- [ ] Polling stops on authorization failure — scenarios below stay green
- [ ] Sidebar renders polled data passively — scenarios below stay green
- [ ] POS layout guards the sidebar — scenarios below stay green

