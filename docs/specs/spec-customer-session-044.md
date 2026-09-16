---
spec_id: customer-session-044
title: Customer Session
status: implemented
created: 2026-09-16
---

# Spec: Customer Session (customer-session-044)

## Purpose

# Customer Session Specification

Cross-subdomain customer authentication session: parent-domain hardened cookie, CSRF-protected mutations, short-lived credentials with refresh rotation, and strict customer/staff subject separation.

## Design

Migrated verbatim from `openspec/specs/customer-session/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`customer-session` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Cross-subdomain session
The system SHALL establish the customer session with an authentication cookie scoped to the platform's parent domain, so that a session created on any storefront subdomain or the central accounts host is recognized by all of them.

#### Scenario: Login on one storefront, recognized on another
- **WHEN** a customer logs in on one vendor storefront subdomain and then visits another vendor storefront subdomain
- **THEN** the customer is already authenticated on the second storefront

### Requirement: Session cookie hardening
The system SHALL transmit the session cookie with the HttpOnly and Secure attributes and an explicit SameSite policy, and SHALL NOT expose the session token to client-side scripts.

#### Scenario: Cookie attributes
- **WHEN** the system establishes a customer session
- **THEN** the session cookie is HttpOnly, Secure, and carries an explicit SameSite attribute appropriate for same-site subdomains

### Requirement: CSRF protection for mutations
The system SHALL protect all customer-authenticated state-changing requests against cross-site request forgery.

#### Scenario: Forged mutation rejected
- **WHEN** a state-changing request arrives without the valid anti-forgery token while carrying a valid session cookie
- **THEN** the system rejects the request

### Requirement: Session lifetime and renewal
The system SHALL keep the customer access credential short-lived and SHALL renew sessions using the existing refresh-token rotation with reuse detection, scoped to a customer subject type distinct from staff users.

#### Scenario: Session renewal
- **WHEN** a customer's short-lived credential expires during activity
- **THEN** the session is renewed transparently using the refresh mechanism without re-prompting for credentials

#### Scenario: Refresh reuse detected
- **WHEN** a refresh token that was already rotated is presented again
- **THEN** the system revokes the token family and requires re-authentication

### Requirement: Customer and staff subjects are distinct
The system SHALL treat customer sessions and staff sessions as distinct subject types: a customer session MUST NOT grant access to staff endpoints, and a staff session MUST NOT grant access to customer endpoints.

#### Scenario: Customer session on staff endpoint
- **WHEN** a request authenticated as a customer reaches a staff-only endpoint
- **THEN** the system rejects it as unauthorized

### Verification checklist

- [ ] Cross-subdomain session — scenarios below stay green
- [ ] Session cookie hardening — scenarios below stay green
- [ ] CSRF protection for mutations — scenarios below stay green
- [ ] Session lifetime and renewal — scenarios below stay green
- [ ] Customer and staff subjects are distinct — scenarios below stay green

