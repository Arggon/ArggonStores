---
spec_id: customer-session-044
title: Customer Session
status: implemented
created: 2026-09-16
---

# Spec: Customer Session (customer-session-044)

## Purpose

Shopper identity is only useful if it follows the customer across every vendor storefront, but the staff/POS token flow (bearer tokens in localStorage) is the wrong transport for a public, shared-machine audience. This capability gives customers a distinct session transport: the refresh token lives in an HttpOnly parent-domain cookie, mutations are CSRF-protected, the access JWT stays in memory, and customer tokens form a revocable family strictly separate from staff token families. Scope: session establishment, transport, renewal, and subject separation; the account lifecycle (register/login/reset/lockout) is owned by `spec-customer-accounts-041`, and the refresh-token mechanics (rotation, reuse detection) by `spec-refresh-tokens-089`.

_Inherits the OpenSpec requirements migrated from `openspec/specs/customer-session/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

The customer session SHALL be established with an HttpOnly, Secure, SameSite=Lax cookie on the platform's parent domain (path-scoped to `/api/account`, lifetime equal to `Jwt:RefreshTokenExpiryDays`), so a login on any storefront subdomain is recognized by all of them. The refresh token SHALL never appear in a response body or be readable by client-side scripts; the access JWT returned in the body SHALL be held in memory only. All customer mutations SHALL require a valid antiforgery token (double-submit via the `X-CSRF-TOKEN` header) in addition to the session. Session renewal SHALL go through `/api/account/refresh`, which rotates the cookie-carried refresh token with reuse detection (a replayed token revokes the whole customer family and clears the cookie). Customer and staff subjects SHALL be strictly separated: customer refresh tokens are rejected by the staff refresh endpoint and vice versa, and the `Customer` authorization policy SHALL bar staff sessions from customer endpoints.

## Acceptance criteria

### Requirement: Cross-subdomain session
The system SHALL establish the customer session with an authentication cookie scoped to the platform's parent domain, so that a session created on any storefront subdomain or the central accounts host is recognized by all of them.

#### Scenario: Login on one storefront, recognized on another
- **WHEN** a customer logs in on one vendor storefront subdomain and then visits another vendor storefront subdomain
- **THEN** the customer is already authenticated on the second storefront

#### Scenario: Localhost does not get a parent-domain cookie
- **WHEN** the configured parent domain is unset or `localhost`
- **THEN** the session cookie SHALL be host-only (no `Domain` attribute), so local development behaves like a single site

### Requirement: Session cookie hardening
The system SHALL transmit the session cookie with the HttpOnly and Secure attributes and an explicit SameSite policy, and SHALL NOT expose the session token to client-side scripts.

#### Scenario: Cookie attributes
- **WHEN** the system establishes a customer session
- **THEN** the session cookie is HttpOnly, Secure, SameSite=Lax, path-scoped to `/api/account`, and carried on the parent domain

#### Scenario: Refresh token never serialized to the client
- **WHEN** a customer registers, logs in, or refreshes
- **THEN** the response body SHALL contain only the access token and customer payload — never the refresh token, which travels only in the cookie

### Requirement: CSRF protection for mutations
The system SHALL protect all customer-authenticated state-changing requests against cross-site request forgery.

#### Scenario: Forged mutation rejected
- **WHEN** a state-changing request arrives without the valid anti-forgery token while carrying a valid session cookie
- **THEN** the system rejects the request before it reaches the handler

#### Scenario: Antiforgery bootstrap
- **WHEN** the client needs an antiforgery token before any mutation
- **THEN** it SHALL fetch a cookie-plus-request-token pair from `GET /api/account/antiforgery/token` and echo the token in the `X-CSRF-TOKEN` header

### Requirement: Session lifetime and renewal
The system SHALL keep the customer access credential short-lived and SHALL renew sessions using refresh-token rotation with reuse detection, scoped to the customer subject type. The refresh token is read from the session cookie (a body value is accepted as fallback for non-cookie clients).

#### Scenario: Session renewal on page load
- **WHEN** a customer opens the storefront with a valid session cookie
- **THEN** the client exchanges the cookie at `/api/account/refresh` without prompting for credentials and the session is restored with a fresh access token

#### Scenario: Refresh reuse detected
- **WHEN** a refresh token that was already rotated is presented again
- **THEN** the system revokes the customer token family, clears the session cookie, and requires re-authentication

#### Scenario: Invalid or absent refresh token
- **WHEN** a refresh arrives with neither a session cookie nor a body token, or with an invalid/expired/foreign-subject token
- **THEN** the response SHALL be `401 Unauthorized`, the session cookie SHALL be deleted, and the client SHALL continue as guest

### Requirement: Customer and staff subjects are distinct
The system SHALL treat customer sessions and staff sessions as distinct subject types: a customer session MUST NOT grant access to staff endpoints, and a staff session MUST NOT grant access to customer endpoints.

#### Scenario: Customer session on staff endpoint
- **WHEN** a request authenticated as a customer reaches a staff-only endpoint
- **THEN** the system rejects it as unauthorized

#### Scenario: Staff refresh token cannot renew a customer session
- **WHEN** a staff-subject refresh token is presented to `/api/account/refresh`
- **THEN** the system rejects it (`401 Unauthorized`) — only `Customer`-subject tokens may renew a customer session

#### Scenario: Customer refresh token rejected by the staff refresh endpoint
- **WHEN** a customer-subject refresh token (no user id) is presented to the staff `/api/auth/refresh`
- **THEN** the response SHALL be `401 Unauthorized` (rotation mechanics owned by `spec-refresh-tokens-089`)

### Verification checklist

- [ ] Cross-subdomain session (incl. localhost host-only path) — scenarios below stay green
- [ ] Session cookie hardening (incl. never-serialized refresh token) — scenarios below stay green
- [ ] CSRF protection for mutations — scenarios below stay green
- [ ] Session lifetime and renewal (incl. reuse-detection and invalid-token failure paths) — scenarios below stay green
- [ ] Customer and staff subjects are distinct (both directions) — scenarios below stay green
