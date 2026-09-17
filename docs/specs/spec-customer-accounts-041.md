---
spec_id: customer-accounts-041
title: Customer Accounts
status: implemented
created: 2026-09-16
---

# Spec: Customer Accounts (customer-accounts-041)

## Purpose

The platform sells to anonymous shoppers, which means orders and carts have no stable identity across visits and vendors cannot recognize returning customers. This capability provides platform-level shopper identity — registration, login, lockout, and profile — shared across all vendor storefronts (one account per email, not per store), deliberately separate from POS staff users so a shopper account can never carry staff privileges. Self-service password reset is DEFERRED (retired until an email/notification layer exists — see the Password reset requirement). Login answers enumeration-sensitively with a single generic error; registration is the accepted exception (see the duplicate-email scenario below).

_Inherits the OpenSpec requirements migrated from `openspec/specs/customer-accounts/spec.md` (OpenSpec → ArggonManager governance migration, 2026-09-16)._

## Synopsis

A shopper SHALL be able to register with a platform-unique email, a password of at least 8 characters containing at least one letter and one digit, a required full name, and an optional phone number; successful registration authenticates the shopper immediately. Login SHALL fail uniformly — a single generic error, no token, dummy hash verification so timing does not reveal whether the email exists — and an account SHALL lock for 15 minutes after 5 consecutive failed attempts (constants in code, not configurable), rejecting even correct credentials until the window elapses. Self-service password reset SHALL NOT be exposed: it is retired until an email/notification layer exists to deliver reset tokens. The profile (full name, phone) SHALL be readable and updatable only by its authenticated owner via the `Customer`-policy endpoints, and an authenticated customer SHALL be able to change their password by verifying the current one. Registering SHALL claim the most recent unclaimed guest order matching the account email, leaving that order's recorded customer data untouched; guest checkout SHALL continue to work with no customer association.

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
- **AND** this deliberate email-existence disclosure is accepted for registration; the enumeration-hardened surface is login (which answers uniformly)

> **Spec-code correction (recorded):** an earlier revision of this spec required duplicate-email rejection to not reveal whether the email exists; the implementation deliberately trades that away at registration (documented in code) while keeping login enumeration-safe. The scenario above records the shipped behavior.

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

### Requirement: Password reset (DEFERRED)
The system SHALL NOT expose a self-service password reset until an email/notification layer exists to deliver reset tokens: tokens that are generated but never delivered are broken UX. The reset endpoints (`POST /api/account/password-reset/request`, `POST /api/account/password-reset/confirm`) SHALL be retired: no handler is registered for POST on those routes, so the API routes such requests to no reset handler and answers `405 Method Not Allowed` (the SPA file fallback matches only GET/HEAD, making 405 the shipped response for any unmatched POST path). The token persistence infra (the `Customer` reset-token hash columns and their migration, plus the 15-minute token lifetime constant) SHALL be retained — historical token data is kept and the flow is expected to come back once delivery exists. Authenticated customers keep the change-password path (current password verified).

#### Scenario: Retired reset endpoints are unreachable
- **WHEN** any client calls the former reset endpoints (`password-reset/request` or `password-reset/confirm`) with POST
- **THEN** the request reaches no reset handler — the system answers `405 Method Not Allowed`, no token material is generated, and no reset pipeline runs

#### Scenario: Password change without self-service reset
- **WHEN** a customer who forgot their password needs access restored before the email layer exists
- **THEN** only operator-assisted paths remain (e.g. an operator sets a new password on the account); the authenticated change-password endpoint continues to serve logged-in customers

> **Spec decision (recorded 2026-09-17, task-password-reset-tokens-are-never-delivered-no-email-layer):** the reset flow shipped with generated-and-persisted single-use hashed tokens but no delivery channel, so shoppers could request a reset and never receive the token. Product decision: retire the request/confirm flow (option b) instead of shipping a broken loop; implementing an email provider is a separate future feature. Historical persisted tokens and the token-hash infra are intentionally NOT deleted; the comeback path is the git history of this change plus the retained infra.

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
- [ ] Password reset retired (reset routes accept no POST handler → `405`; deferral + comeback path recorded) — scenarios below stay green
- [ ] Customer profile data — scenarios below stay green
- [ ] Guest order claiming on registration — scenarios below stay green
- [ ] Guest checkout remains supported — scenarios below stay green
