---
spec_id: session-persistence-100
title: Session Persistence
status: implemented
created: 2026-09-16
---

# Spec: Session Persistence (session-persistence-100)

## Purpose

# Session Persistence

Blazor WASM silent auth refresh, proactive token renewal timer, cross-tab auth sync, and resilient 401 handling in ApiClient.

_Absorbs `api-client-error-handling-001`'s 401 silent-refresh requirement (API client error handling), consolidated 2026-09-16. Where the two specs diverged, the token-manager routing here is authoritative; `api-client-error-handling-001` keeps the `ApiException` contract and defers 401 behavior to this spec._

## Design

Migrated verbatim from `openspec/specs/session-persistence/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`session-persistence` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Silent 401 handling
The Blazor `ApiClient` SHALL attempt to refresh the access token before redirecting to the login page on 401 responses. The 401 interception SHALL be implemented inside `ApiClient` itself, not in individual consumers. `ApiClient` SHALL request the refresh through the centralized token manager and SHALL NOT directly mutate token state.

#### Scenario: 401 triggers refresh attempt
- **WHEN** the API returns `401 Unauthorized` for any authenticated request
- **THEN** the `ApiClient` SHALL trigger a refresh through the token manager, which POSTs to `/api/auth/refresh` with the stored refresh token
- **AND** if refresh succeeds, the original request SHALL be retried with the new access token
- **AND** the user SHALL NOT be redirected to `/login`

#### Scenario: Failed refresh redirects to login
- **WHEN** the API returns `401 Unauthorized` AND the subsequent refresh also returns 401
- **THEN** the user SHALL be logged out (local state cleared)
- **AND** redirected to `/login`
- **AND** `ApiException` SHALL NOT be thrown — redirect takes precedence

#### Scenario: Concurrent 401s queued during refresh
- **WHEN** multiple requests receive 401 simultaneously
- **THEN** only the first request SHALL trigger the refresh call
- **AND** subsequent requests SHALL wait for the refresh to complete
- **AND** all queued requests SHALL be retried with the new token on success

#### Scenario: 401 on retry after successful refresh → logout + redirect
- **WHEN** the refresh succeeds and the retried request returns `401` again
- **THEN** the user SHALL be logged out (local state cleared)
- **AND** redirected to `/login`
- **AND** an `ApiException` SHALL NOT be thrown to the original caller (redirect takes precedence)

#### Scenario: Raw methods handle 401 like other authenticated methods
- **WHEN** `GetRawAsync` or `PostRawAsync` receives `401`
- **THEN** the token refresh SHALL be attempted through the token manager and the request retried with the new token
- **AND** if the refresh fails, the user SHALL be logged out and redirected to `/login`

#### Scenario: 401 on Public* methods not intercepted
- **WHEN** a `Public*` method in `ApiClient` receives `401`
- **THEN** `ApiException` SHALL be thrown with status 401
- **AND** no refresh or redirect SHALL occur

### Requirement: Proactive token refresh
The Blazor client SHALL proactively refresh the access token before it expires.

#### Scenario: Refresh timer starts after login
- **WHEN** a user logs in
- **THEN** a timer SHALL be set to fire at 75% of the access token's lifetime (6 hours for an 8-hour token)
- **AND** when the timer fires, `/api/auth/refresh` SHALL be called automatically

#### Scenario: Timer resets after manual refresh
- **WHEN** a proactive refresh succeeds
- **THEN** the timer SHALL be reset based on the new access token's expiry

#### Scenario: Timer stops on logout
- **WHEN** the user logs out
- **THEN** the refresh timer SHALL be cancelled

### Requirement: Access token in memory only
The access token SHALL be kept exclusively in memory and not persisted to localStorage.

#### Scenario: Access token not in localStorage
- **WHEN** the application starts
- **THEN** `pos_token` SHALL NOT be read from localStorage
- **AND** the access token SHALL only exist in the `AuthState` in-memory property

#### Scenario: Refresh token in localStorage
- **WHEN** the application starts
- **THEN** the refresh token SHALL be read from localStorage under a new key `pos_refresh_token`
- **AND** if present, it SHALL be used to obtain a fresh access token via `/api/auth/refresh`

### Requirement: Boot-time token restoration
On application load, the Blazor client SHALL restore the session from the persisted refresh token.

#### Scenario: Valid refresh token on boot restores session
- **WHEN** the application starts AND a valid refresh token exists in localStorage
- **THEN** `/api/auth/refresh` SHALL be called automatically
- **AND** on success, the user SHALL be authenticated with the new access token
- **AND** the user SHALL NOT be redirected to `/login`

#### Scenario: Expired refresh token on boot redirects to login
- **WHEN** the application starts AND the stored refresh token is expired or invalid
- **THEN** the refresh token SHALL be removed from localStorage
- **AND** the user SHALL be redirected to `/login`

### Requirement: Cross-tab authentication synchronization
Authentication state SHALL be synchronized across browser tabs using event signals only. Token values SHALL NOT be transmitted over the cross-tab channel.

#### Scenario: Login in one tab updates other tabs
- **WHEN** a user logs in on one browser tab
- **THEN** all other tabs SHALL detect the login event
- **AND** they SHALL update their auth state to reflect the authenticated session

#### Scenario: Logout in one tab updates other tabs
- **WHEN** a user logs out on one browser tab
- **THEN** all other tabs SHALL detect the logout event
- **AND** they SHALL clear their auth state and redirect to `/login`

#### Scenario: Cross-tab sync uses BroadcastChannel API
- **WHEN** auth state changes in any tab
- **THEN** the change SHALL be broadcast via the `BroadcastChannel` API
- **AND** a JS interop wrapper SHALL handle channel messages

#### Scenario: No token values broadcast across tabs
- **WHEN** any auth event is broadcast between tabs
- **THEN** the message SHALL contain only an event signal
- **AND** no access token or refresh token value SHALL be included in the message

### Verification checklist

- [ ] Silent 401 handling (incl. 401 retry-after-refresh logout, raw-method 401 handling) — scenarios below stay green
- [ ] Proactive token refresh — scenarios below stay green
- [ ] Access token in memory only — scenarios below stay green
- [ ] Boot-time token restoration — scenarios below stay green
- [ ] Cross-tab authentication synchronization — scenarios below stay green

