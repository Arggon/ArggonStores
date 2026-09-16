---
spec_id: customer-accounts-041
title: Customer Accounts
status: implemented
created: 2026-09-16
---

# Spec: Customer Accounts (customer-accounts-041)

## Purpose

# Customer Accounts Specification

Platform-level shopper identity (registration, login, password reset, lockout, profile) shared across all vendor storefronts, separate from POS staff users.

## Design

Migrated verbatim from `openspec/specs/customer-accounts/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`customer-accounts` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Customer registration
The system SHALL allow a shopper to create a customer account with an email address and a password, plus optional full name and phone number. The email SHALL be unique across the platform (shared by all vendor stores). Passwords MUST meet the platform's minimum strength policy.

#### Scenario: Successful registration
- **WHEN** a shopper submits a registration with a new email, a valid password, and their name
- **THEN** the account is created and the shopper is authenticated

#### Scenario: Duplicate email
- **WHEN** a shopper submits a registration with an email already registered
- **THEN** the system rejects the registration and does not reveal whether the email exists to unauthenticated callers beyond the minimum needed for the shopper to proceed

### Requirement: Customer login and logout
The system SHALL allow a registered customer to authenticate with email and password, and to end their session on request.

#### Scenario: Successful login
- **WHEN** a customer submits valid credentials
- **THEN** the system establishes an authenticated session for the customer

#### Scenario: Invalid credentials
- **WHEN** a customer submits an unknown email or a wrong password
- **THEN** authentication fails with a single generic error message

### Requirement: Failed-attempt lockout
The system SHALL lock a customer account temporarily after a configurable number of consecutive failed login attempts, and SHALL allow logins again after the lockout window elapses.

#### Scenario: Account locks after repeated failures
- **WHEN** the configured number of consecutive failed attempts is reached for an account
- **THEN** further login attempts fail until the lockout window expires, even with correct credentials

### Requirement: Password reset
The system SHALL allow a customer to request a password reset and to set a new password using a single-use, short-lived token delivered to the account email.

#### Scenario: Reset request for any email
- **WHEN** a shopper requests a reset for any email address
- **THEN** the system responds identically whether or not the account exists

#### Scenario: Reset with valid token
- **WHEN** a customer submits a new password with a valid, unexpired, unused reset token
- **THEN** the password is changed, the token is invalidated, and existing refresh sessions are revoked

### Requirement: Customer profile data
The system SHALL store each customer's full name and phone number as editable profile data, readable and updatable only by the authenticated customer.

#### Scenario: Customer updates profile
- **WHEN** an authenticated customer submits updated profile data
- **THEN** the profile is persisted and returned on subsequent profile reads

#### Scenario: Profile is private
- **WHEN** an unauthenticated caller requests a customer profile
- **THEN** the request is rejected

### Requirement: Guest order claiming on registration
The system SHALL link the most recent guest order whose customer email matches the email of a newly registered account to that customer's account. The order's recorded customer data snapshot SHALL remain unchanged.

#### Scenario: Registration with prior guest order
- **WHEN** a shopper registers with an email that matches a previous guest order
- **THEN** that order becomes visible in the customer's order history while its stored customer data remains as originally submitted

### Requirement: Guest checkout remains supported
The system SHALL continue to allow unauthenticated shoppers to complete checkout exactly as before, with the customer association on the resulting order left unset.

#### Scenario: Guest checkout unaffected
- **WHEN** an unauthenticated shopper completes checkout
- **THEN** the order is created without a customer association and no authentication is required

### Verification checklist

- [ ] Customer registration — scenarios below stay green
- [ ] Customer login and logout — scenarios below stay green
- [ ] Failed-attempt lockout — scenarios below stay green
- [ ] Password reset — scenarios below stay green
- [ ] Customer profile data — scenarios below stay green
- [ ] Guest order claiming on registration — scenarios below stay green
- [ ] Guest checkout remains supported — scenarios below stay green

