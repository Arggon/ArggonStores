---
spec_id: customer-accounts-041
title: Customer Accounts
status: implemented
created: 2026-09-16
---

# Spec: Customer Accounts (customer-accounts-041)

## Purpose

The platform sells to anonymous shoppers, which means orders and carts have no stable identity across visits and vendors cannot recognize returning customers. This capability provides platform-level shopper identity — registration, login, password reset, lockout, and profile — shared across all vendor storefronts (one account per email, not per store), deliberately separate from POS staff users so a shopper account can never carry staff privileges. Enumeration-sensitive paths (login, password reset) answer uniformly; registration is the accepted exception (see the duplicate-email scenario below).

_Inherits the OpenSpec requirements migrated from `openspec/specs/customer-accounts/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

A shopper SHALL be able to register with a platform-unique email, a password of at least 8 characters containing at least one letter and one digit, a required full name, and an optional phone number; successful registration authenticates the shopper immediately. Login SHALL fail uniformly — a single generic error, no token, dummy hash verification so timing does not reveal whether the email exists — and an account SHALL lock for 15 minutes after 5 consecutive failed attempts (constants in code, not configurable), rejecting even correct credentials until the window elapses. Password reset SHALL use a single-use, 15-minute hashed token and SHALL revoke all of the customer's refresh sessions on success. The profile (full name, phone) SHALL be readable and updatable only by its authenticated owner via the `Customer`-policy endpoints. Registering SHALL claim the most recent unclaimed guest order matching the account email, leaving that order's recorded customer data untouched; guest checkout SHALL continue to work with no customer association.

## Acceptance criteria

### Requirement: Customer registration
The system SHALL allow a shopper to create a customer account with an email address and a password, plus optional phone number and a required full name. The email SHALL be unique across the platform (shared by all vendor stores). Passwords MUST meet the platform's minimum strength policy (at least 8 characters with at least one letter and one digit).

#### Scenario: Successful registration
- **WHEN** a shopper submits a registration with a new email, a valid password, and their name
- **THEN** the account is created and the shopper is authenticated

#### Scenario: Invalid registration input
- **WHEN** a shopper submits a registration with a malformed/empty email, a password below the strength policy, or an empty full name
- **THEN** the system rejects the registration with a `400 Bad Request` identifying the failing field, and no account is created

#### Scenario: Duplicate email
- **WHEN** a shopper submits a registration with an email already registered
- **THEN** the system rejects the registration with `409 Conflict` ("An account with this email already exists")
- **AND** this deliberate email-existence disclosure is accepted for registration; the enumeration-hardened surfaces are login and password reset (which answer uniformly)

> **Spec-code correction (recorded):** an earlier revision of this spec required duplicate-email rejection to not reveal whether the email exists; the implementation deliberately trades that away at registration (documented in code) while keeping login and password-reset enumeration-safe. The scenario above records the shipped behavior.

### Requirement: Customer login and logout
The system SHALL allow a registered customer to authenticate with email and password, and to end their session on request.

#### Scenario: Successful login
- **WHEN** a customer submits valid credentials
- **THEN** the system establishes an authenticated session for the customer

#### Scenario: Invalid credentials
- **WHEN** a customer submits an unknown email or a wrong password
- **THEN** authentication fails with a single generic error message (`401 Unauthorized`), regardless of whether the email exists — unknown emails are answered with a dummy password verification so response timing does not reveal account existence

### Requirement: Failed-attempt lockout
The system SHALL lock a customer account temporarily after 5 consecutive failed login attempts (constant in code), and SHALL allow logins again after the 15-minute lockout window elapses.

#### Scenario: Account locks after repeated failures
- **WHEN** 5 consecutive failed attempts are reached for an account
- **THEN** further login attempts fail until the lockout window expires, even with correct credentials — the lockout is checked before credential verification and consumes the same generic error path

#### Scenario: Inactive account is treated as unknown
- **WHEN** a login targets a deactivated account
- **THEN** the response SHALL be the same generic failure as an unknown email (no credential check, no lockout state change)

### Requirement: Password reset
The system SHALL allow a customer to request a password reset and to set a new password using a single-use, short-lived (15 minutes) token tied to the account email.

#### Scenario: Reset request for any email
- **WHEN** a shopper requests a reset for any email address
- **THEN** the system responds identically whether or not the account exists
- **AND** no reset token is exposed in the HTTP response or logs — email delivery is deferred until the notification layer exists (see spec-code gap below)

#### Scenario: Reset with valid token
- **WHEN** a customer submits a new password with a valid, unexpired, unused reset token
- **THEN** the password is changed, the token is invalidated, and all existing customer refresh sessions are revoked

#### Scenario: Reset with invalid or expired token
- **WHEN** a customer submits a reset with a wrong, expired, or already-used token (or an unknown email)
- **THEN** the system answers with a single generic `400 Bad Request` — it never reveals whether the token was wrong, expired, or the email unregistered

> **Spec-code gap (filed for follow-up):** the reset token is generated and stored but never delivered — the email/notification layer does not exist yet, so shoppers cannot actually complete a self-service reset. The endpoint contract above is real; the delivery channel is missing.

### Requirement: Customer profile data
The system SHALL store each customer's full name and phone number as editable profile data, readable and updatable only by the authenticated customer.

#### Scenario: Customer updates profile
- **WHEN** an authenticated customer submits updated profile data
- **THEN** the profile is persisted and returned on subsequent profile reads

#### Scenario: Profile is private
- **WHEN** an unauthenticated caller requests a customer profile
- **THEN** the request is rejected (`401 Unauthorized`)

### Requirement: Guest order claiming on registration
The system SHALL link the most recent unclaimed guest order whose customer email matches the email of a newly registered account to that customer's account. The order's recorded customer data snapshot SHALL remain unchanged.

#### Scenario: Registration with prior guest order
- **WHEN** a shopper registers with an email that matches a previous guest order
- **THEN** that order becomes visible in the customer's order history while its stored customer data remains as originally submitted

### Requirement: Guest checkout remains supported
The system SHALL continue to allow unauthenticated shoppers to complete checkout exactly as before, with the customer association on the resulting order left unset.

#### Scenario: Guest checkout unaffected
- **WHEN** an unauthenticated shopper completes checkout
- **THEN** the order is created without a customer association and no authentication is required

### Verification checklist

- [ ] Customer registration (incl. invalid-input and duplicate-email error paths) — scenarios below stay green
- [ ] Customer login and logout (incl. enumeration-safe failure) — scenarios below stay green
- [ ] Failed-attempt lockout (incl. inactive-account path) — scenarios below stay green
- [ ] Password reset (incl. invalid-token path, delivery gap recorded) — scenarios below stay green
- [ ] Customer profile data — scenarios below stay green
- [ ] Guest order claiming on registration — scenarios below stay green
- [ ] Guest checkout remains supported — scenarios below stay green
