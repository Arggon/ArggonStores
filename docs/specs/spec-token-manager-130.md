---
spec_id: token-manager-130
title: Token Manager
status: implemented
created: 2026-09-16
---

# Spec: Token Manager (token-manager-130)

## Purpose

When 401 interception, a proactive timer, and boot-time restoration can all decide to refresh independently, naively implemented refreshes race each other: duplicate `/api/auth/refresh` calls burn rotation (the second call sees an already-rotated token and triggers family revocation — logging the user out). This capability gives the WASM client one application-wide owner of refresh single-flight and token mutation, so refresh is cheap, at-most-once, and never resurrects a logged-out session. Scope: client-side token lifecycle only; the server rotation contract is owned by `spec-refresh-tokens-089`, and when refresh is triggered by 401s by `spec-session-persistence-100`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/token-manager/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

`IAuthState` SHALL expose `AccessToken` and `RefreshToken` as read-only; all token mutation SHALL go through the singleton token manager, which SHALL update the access and refresh token pair atomically. Concurrent refresh attempts SHALL be serialized behind a single-application-wide lock so that at most one POST to `/api/auth/refresh` is in flight at any time, regardless of DI scope. A caller that waited on the lock while the tokens were rotated SHALL skip its own refresh call entirely (post-lock re-validation). A refresh that completes after a logout SHALL have its result discarded via a session-generation check, so the user remains logged out. A refresh attempt SHALL fail immediately (no HTTP call) when no refresh token is held, and when the refresh call returns non-success the manager SHALL report the failure to all waiting callers without mutating token state.

## Acceptance criteria

### Requirement: Encapsulated token state
The client-side authentication state SHALL NOT expose mutable token properties. `IAuthState` SHALL expose `AccessToken` and `RefreshToken` as read-only, and all token mutation SHALL go through a dedicated token manager service.

#### Scenario: Token properties are read-only on the interface
- **WHEN** any consumer of `IAuthState` accesses `AccessToken` or `RefreshToken`
- **THEN** the consumer SHALL only be able to read the values
- **AND** the interface SHALL NOT expose public setters for either property

#### Scenario: Tokens updated atomically through the token manager
- **WHEN** a refresh or login produces new tokens
- **THEN** the access token and refresh token SHALL be updated together through the token manager
- **AND** consumers SHALL observe either the old pair or the new pair, never an interleaved mix

### Requirement: Centralized refresh coordination
Token refresh SHALL be coordinated by a single application-wide token manager so that only one refresh call is in flight at any time, regardless of DI scopes.

#### Scenario: Concurrent refresh attempts produce one HTTP refresh call
- **WHEN** two or more refresh requests are started simultaneously (e.g., two 401s, or a timer refresh racing a 401 refresh)
- **THEN** only one POST to `/api/auth/refresh` SHALL be issued
- **AND** all waiting callers SHALL receive the same result

#### Scenario: Waiting caller skips refresh when tokens were already rotated
- **WHEN** a caller waits for an in-flight refresh AND the tokens were already replaced while it waited
- **THEN** no additional refresh call SHALL be made for that caller

#### Scenario: Refresh without a stored refresh token fails without an HTTP call
- **WHEN** `RefreshAsync` is invoked while no refresh token is held (anonymous session or post-logout)
- **THEN** no POST SHALL be issued
- **AND** the refresh SHALL report failure immediately

#### Scenario: Failed refresh call mutates no token state
- **WHEN** the `/api/auth/refresh` call returns a non-success status or an unreadable body
- **THEN** no token values SHALL be written to `AuthState`
- **AND** all waiting callers SHALL observe a failed refresh

#### Scenario: Logout cancels an in-flight refresh result
- **WHEN** the user logs out (or a remote-tab logout arrives) while a refresh is in flight
- **THEN** the in-flight refresh result SHALL NOT be applied to the cleared session
- **AND** the user SHALL remain logged out

### Verification checklist

- [ ] Encapsulated token state — scenarios below stay green
- [ ] Centralized refresh coordination (incl. no-token and failed-call failure paths) — scenarios below stay green
