---
spec_id: session-persistence-100
title: Session Persistence
status: implemented
created: 2026-09-16
---

# Spec: Session Persistence (session-persistence-100)

## Purpose

A Blazor WASM session that dies with the access token forces an 8-hourly re-login and punishes every page reload. This capability keeps the staff/POS session alive without compromising token hygiene: the access token exists only in memory, only the refresh token is persisted, 401s are repaired invisibly by a single-flight refresh, a proactive timer renews the token before expiry, and browser tabs stay consistent through event-only signals. This spec is the authoritative owner of the silent-401 contract; `spec-api-client-error-handling-001` keeps the `ApiException` surfacing contract and defers 401 behavior here.

_Inherits the OpenSpec requirements migrated from `openspec/specs/session-persistence/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16); absorbs `api-client-error-handling-001`'s 401 silent-refresh requirement (consolidated 2026-09-16)._

## Synopsis

On any authenticated request answered 401 while an access token is held, `ApiClient` SHALL trigger exactly one refresh through the singleton token manager (which POSTs `/api/auth/refresh`) and SHALL retry the original request with the new token on success. When the refresh fails, or the retried request is 401 again, the client SHALL clear local auth state, redirect to `/login`, and SHALL NOT throw `ApiException` to the caller (the pipeline ends with an `OperationCanceledException` after the redirect). A proactive timer SHALL fire at 75% of the access token's remaining lifetime and renew the token without user interaction. The access token SHALL never touch localStorage (`pos_token`/`pos_user` are actively removed); only the refresh token under `pos_refresh_token` is persisted, and at boot a valid stored refresh token restores the session while an invalid one is cleared and the user is sent to `/login`. Auth changes SHALL be broadcast cross-tab via `BroadcastChannel` as event signals only (`logged-in`/`logged-out`), never carrying token values.

## Acceptance criteria

### Requirement: Silent 401 handling
The Blazor `ApiClient` SHALL attempt to refresh the access token before redirecting to the login page on 401 responses. The 401 interception SHALL be implemented inside `ApiClient` itself, not in individual consumers. `ApiClient` SHALL request the refresh through the centralized token manager and SHALL NOT directly mutate token state.

#### Scenario: 401 triggers refresh attempt
- **WHEN** the API returns `401 Unauthorized` for any authenticated request
- **THEN** the `ApiClient` SHALL trigger a refresh through the token manager, which POSTs to `/api/auth/refresh` with the stored refresh token
- **AND** if refresh succeeds, the original request SHALL be retried with the new access token
- **AND** the user SHALL NOT be redirected to `/login`

#### Scenario: 401 without a held access token is not intercepted
- **WHEN** the API returns `401 Unauthorized` while no access token is held in memory (e.g. an anonymous call made through an authenticated method)
- **THEN** no refresh SHALL be attempted
- **AND** `ApiException` with status 401 SHALL surface to the caller per `spec-api-client-error-handling-001`

#### Scenario: Failed refresh redirects to login
- **WHEN** the API returns `401 Unauthorized` AND the subsequent refresh also fails
- **THEN** the user SHALL be logged out (local state cleared)
- **AND** redirected to `/login`
- **AND** `ApiException` SHALL NOT be thrown — the request pipeline ends with an `OperationCanceledException` after the redirect

#### Scenario: Concurrent 401s queued during refresh
- **WHEN** multiple requests receive 401 simultaneously
- **THEN** only the first request SHALL trigger the refresh call
- **AND** subsequent requests SHALL wait for the refresh to complete
- **AND** all queued requests SHALL be retried with the new token on success

#### Scenario: 401 on retry after successful refresh → logout + redirect
- **WHEN** the refresh succeeds and the retried request returns `401` again
- **THEN** the user SHALL be logged out (local state cleared)
- **AND** redirected to `/login`
- **AND** an `ApiException` SHALL NOT be thrown to the original caller (the pipeline ends with an `OperationCanceledException` after the redirect)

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
- **THEN** a timer SHALL be set to fire at 75% of the access token's remaining lifetime (6 hours for a fresh 8-hour token)
- **AND** when the timer fires, `/api/auth/refresh` SHALL be called automatically

#### Scenario: Unreadable access token falls back to the default delay
- **WHEN** the access token cannot be parsed (or no token is held) when scheduling the refresh
- **THEN** the timer SHALL fall back to the default 6-hour delay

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
- **AND** any legacy `pos_token`/`pos_user` entries SHALL be actively removed (one-time migration)
- **AND** the access token SHALL only exist in the `AuthState` in-memory property

#### Scenario: Refresh token in localStorage
- **WHEN** the application starts
- **THEN** the refresh token SHALL be read from localStorage under the key `pos_refresh_token`
- **AND** if present, it SHALL be used to obtain a fresh access token via `/api/auth/refresh`

### Requirement: Boot-time token restoration
On application load, the Blazor client SHALL restore the session from the persisted refresh token.

#### Scenario: Valid refresh token on boot restores session
- **WHEN** the application starts AND a valid refresh token exists in localStorage
- **THEN** `/api/auth/refresh` SHALL be called automatically
- **AND** on success, the user SHALL be authenticated with the new access token and the proactive refresh timer SHALL be scheduled
- **AND** the user SHALL NOT be redirected to `/login`

#### Scenario: Expired refresh token on boot redirects to login
- **WHEN** the application starts AND the stored refresh token is expired or invalid
- **THEN** the refresh token SHALL be removed from localStorage
- **AND** the user SHALL be redirected to `/login`

#### Scenario: Boot refresh network failure does not strand the app
- **WHEN** the boot-time refresh call throws (network or server unavailable)
- **THEN** the failure SHALL be logged as a warning
- **AND** the stored refresh token SHALL be cleared and the user redirected to `/login`

### Requirement: Cross-tab authentication synchronization
Authentication state SHALL be synchronized across browser tabs using event signals only. Token values SHALL NOT be transmitted over the cross-tab channel.

#### Scenario: Login in one tab updates other tabs
- **WHEN** a user logs in on one browser tab
- **THEN** all other tabs SHALL detect the login event
- **AND** a tab that already holds a refresh token but no access token SHALL renew its session on the signal

#### Scenario: Logout in one tab updates other tabs
- **WHEN** a user logs out on one browser tab
- **THEN** all other tabs SHALL detect the logout event
- **AND** they SHALL clear their auth state (no forced redirect from the remote event; the local user stays on the current page until the next navigation)

#### Scenario: Cross-tab sync uses BroadcastChannel API
- **WHEN** auth state changes in any tab
- **THEN** the change SHALL be broadcast via the `BroadcastChannel` API
- **AND** a JS interop wrapper SHALL handle channel messages

#### Scenario: No token values broadcast across tabs
- **WHEN** any auth event is broadcast between tabs
- **THEN** the message SHALL contain only an event signal (`logged-in` or `logged-out`)
- **AND** no access token or refresh token value SHALL be included in the message

### Verification checklist

- [ ] Silent 401 handling (incl. no-token 401 path, 401 retry-after-refresh logout, raw-method 401 handling) — scenarios below stay green
- [ ] Proactive token refresh (incl. fallback delay) — scenarios below stay green
- [ ] Access token in memory only (incl. legacy-key migration) — scenarios below stay green
- [ ] Boot-time token restoration (incl. network-failure path) — scenarios below stay green
- [ ] Cross-tab authentication synchronization — scenarios below stay green
