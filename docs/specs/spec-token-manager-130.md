---
spec_id: token-manager-130
title: Token Manager
status: implemented
created: 2026-09-16
---

# Spec: Token Manager (token-manager-130)

## Purpose

# Token Manager Specification

Client-side token lifecycle service that encapsulates access/refresh token state mutation and coordinates concurrent refresh attempts in the Blazor WASM client.

## Design

Migrated verbatim from `openspec/specs/token-manager/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`token-manager` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

#### Scenario: Logout cancels an in-flight refresh result
- **WHEN** the user logs out (or a remote-tab logout arrives) while a refresh is in flight
- **THEN** the in-flight refresh result SHALL NOT be applied to the cleared session
- **AND** the user SHALL remain logged out

### Verification checklist

- [ ] Encapsulated token state — scenarios below stay green
- [ ] Centralized refresh coordination — scenarios below stay green

