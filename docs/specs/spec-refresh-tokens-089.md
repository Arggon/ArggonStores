---
spec_id: refresh-tokens-089
title: Refresh Tokens
status: implemented
created: 2026-09-16
---

# Spec: Refresh Tokens (refresh-tokens-089)

## Purpose

Stateless JWTs cannot be revoked, so a stolen 8-hour staff access token would remain valid until expiry. This capability adds a server-side refresh-token layer: opaque random tokens (never JWTs) stored as SHA-256 hashes in the database, rotated on every use, with reuse detection that revokes the whole token family on suspected theft, plus explicit revocation on logout and background pruning of dead rows. Scope: staff refresh flow on `/api/auth/*`; the customer-subject token plumbing lives in the same `RefreshTokens` store and its storefront-facing flow is owned by `spec-customer-session-044`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/refresh-tokens/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

A successful staff login to `/api/auth/login` SHALL return an `accessToken` (JWT, HMAC-SHA256, `Jwt:ExpiryHours` lifetime), an opaque 256-bit refresh token, and the `user` payload; an invalid login SHALL return 401 with no tokens. A valid, non-expired, non-revoked refresh token POSTed to `/api/auth/refresh` SHALL be rotated: the old row is revoked and replaced-by-linked, and a new `{ accessToken, refreshToken, user }` pair is returned. An expired, revoked, or already-rotated refresh token SHALL yield 401; presenting a rotated token additionally revokes every refresh token of that user (family revocation). The logout endpoint SHALL accept `{ refreshToken }`, revoke the matching row, and return 200. Expired and revoked rows SHALL be pruned in the background starting one hour after startup and repeating every 24 hours.

## Acceptance criteria

### Requirement: Login returns refresh token
The system SHALL return both an access token and an opaque refresh token on successful login.

#### Scenario: Login returns access and refresh tokens
- **WHEN** a valid username and password are POSTed to `/api/auth/login`
- **THEN** the response SHALL include `accessToken`, `refreshToken`, and `user`
- **AND** the `refreshToken` SHALL be an opaque string (not a JWT)

#### Scenario: Login with invalid credentials does not return tokens
- **WHEN** an invalid username or password is POSTed to `/api/auth/login`
- **THEN** the response SHALL be `401 Unauthorized`
- **AND** no tokens SHALL be returned

### Requirement: Refresh token rotation
The system SHALL support refresh token rotation: each use of a refresh token invalidates it and issues a new one.

#### Scenario: Valid refresh token returns new pair
- **WHEN** a valid, non-expired, non-revoked refresh token is POSTed to `/api/auth/refresh`
- **THEN** the old refresh token SHALL be revoked
- **AND** a new access token and new refresh token SHALL be returned
- **AND** the response body SHALL be `{ accessToken, refreshToken, user }`

#### Scenario: Expired refresh token returns 401
- **WHEN** an expired refresh token is POSTed to `/api/auth/refresh`
- **THEN** the response SHALL be `401 Unauthorized`
- **AND** a token expired for 60 seconds or less SHALL still be accepted (clock-skew grace); only tokens expired for more than 60 seconds SHALL be rejected

#### Scenario: Revoked refresh token returns 401
- **WHEN** a revoked refresh token is POSTed to `/api/auth/refresh`
- **THEN** the response SHALL be `401 Unauthorized`

#### Scenario: Reused refresh token returns 401 (token theft detection)
- **WHEN** a previously rotated refresh token is POSTed to `/api/auth/refresh`
- **THEN** the response SHALL be `401 Unauthorized`
- **AND** all refresh tokens for that user SHALL be revoked (familial revocation)

#### Scenario: Unknown refresh token returns 401 without family revocation
- **WHEN** a refresh token whose hash matches no stored row is POSTed to `/api/auth/refresh`
- **THEN** the response SHALL be `401 Unauthorized`
- **AND** no revocation SHALL be performed (there is no family to revoke)

### Requirement: Logout invalidates refresh token
The system SHALL allow users to invalidate their refresh token via a logout endpoint.

#### Scenario: Logout with valid refresh token returns 200
- **WHEN** a valid refresh token is POSTed to `/api/auth/logout`
- **THEN** the response SHALL be `200 OK`
- **AND** the token SHALL be marked as revoked in the database

#### Scenario: Logout without refresh token returns 200 and is a no-op
- **WHEN** a POST to `/api/auth/logout` has an empty or missing `refreshToken`
- **THEN** the response SHALL be `200 OK` and no database change SHALL be made (the client always clears local state regardless of the server outcome)

> **Spec-code gap (recorded, not invented):** an earlier revision of this spec required `400 Bad Request` for the empty-token case; the implementation deliberately treats logout as idempotent and always returns 200. The scenario above records the shipped behavior.

### Requirement: Refresh tokens stored in database
The system SHALL store refresh tokens in a `RefreshTokens` database table with hashed token values.

#### Scenario: Refresh token row is created on login
- **WHEN** a user logs in successfully
- **THEN** a new row SHALL be inserted into the `RefreshTokens` table
- **AND** the stored `TokenHash` SHALL be the SHA-256 hash of the opaque token
- **AND** the token SHALL have an `ExpiresAt` set to `CreatedAt + RefreshTokenExpiryDays`

#### Scenario: Refresh token row is revoked on rotate
- **WHEN** a refresh token is rotated via `/api/auth/refresh`
- **THEN** the original row SHALL have `RevokedAt` set to the current time
- **AND** a new row SHALL be inserted with `ReplacedByTokenHash` pointing to the new hash

### Requirement: Access token remains unchanged
The access token SHALL remain a JWT with HMAC-SHA256, same claims as before.

#### Scenario: Access token has same structure
- **WHEN** a user logs in
- **THEN** the `accessToken` SHALL be a valid JWT signed with HMAC-SHA256
- **AND** it SHALL contain `UserId`, `Username`, `Role`, `Sub`, and `Jti` claims
- **AND** its expiry SHALL be determined by `Jwt:ExpiryHours` (default 8h)

### Requirement: Refresh token pruning runs on a delayed schedule
The system SHALL prune expired and revoked refresh tokens in the background starting one hour after application startup, repeating every 24 hours, without performing database work during startup.

#### Scenario: First prune is delayed after startup
- **WHEN** the application starts
- **THEN** no pruning database query SHALL run until one hour has elapsed

#### Scenario: Pruning repeats every 24 hours
- **WHEN** a prune cycle completes successfully
- **THEN** the next cycle SHALL be scheduled 24 hours later

#### Scenario: Pruning failure does not stop the schedule
- **WHEN** a prune cycle fails (for example, the database is unavailable)
- **THEN** the error SHALL be logged
- **AND** the next cycle SHALL still be scheduled 24 hours later

#### Scenario: Shutdown stops the cleanup loop
- **WHEN** the application initiates shutdown during a wait between cycles
- **THEN** the cleanup loop SHALL stop promptly without throwing unhandled errors

### Requirement: Refresh tokens for customer subjects
The system SHALL issue refresh tokens for customer sessions with the subject type recorded so customer and staff token families are independently revocable; customer-family rotation and reuse detection follow the same mechanics as the staff flow.

#### Scenario: Customer refresh flow
- **WHEN** a customer session is renewed
- **THEN** the refresh token is rotated and the previous token is invalidated, identical to the staff flow

#### Scenario: Customer token rejected by the staff refresh endpoint
- **WHEN** a refresh token whose subject is a customer (no `UserId`) is POSTed to the staff `/api/auth/refresh` endpoint
- **THEN** the response SHALL be `401 Unauthorized` — customer sessions renew only through the customer refresh endpoint owned by `spec-customer-session-044`

### Verification checklist

- [ ] Login returns refresh token — scenarios below stay green
- [ ] Refresh token rotation (incl. expiry grace, unknown-token path) — scenarios below stay green
- [ ] Logout invalidates refresh token (idempotent 200, see spec-code gap note) — scenarios below stay green
- [ ] Refresh tokens stored in database — scenarios below stay green
- [ ] Access token remains unchanged — scenarios below stay green
- [ ] Refresh token pruning runs on a delayed schedule — scenarios below stay green
- [ ] Refresh tokens for customer subjects (staff endpoint rejects customer tokens; renewal owned by spec-customer-session-044) — scenarios below stay green
