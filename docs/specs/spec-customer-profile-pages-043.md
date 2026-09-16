---
spec_id: customer-profile-pages-043
title: Customer Profile Pages
status: implemented
created: 2026-09-16
---

# Spec: Customer Profile Pages (customer-profile-pages-043)

## Purpose

# Customer Profile Pages Specification

Central account pages for the authenticated shopper: profile editing, saved-address management, password change, and cross-store order history, restricted to customer sessions.

## Design

Migrated verbatim from `openspec/specs/customer-profile-pages/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`customer-profile-pages` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: My profile page
The system SHALL provide a "My profile" page on the central accounts host where the authenticated customer can view and update their name and phone, manage saved addresses (add, edit, remove, set default), and change their password. The page SHALL be accessible only to authenticated customers.

#### Scenario: Customer updates profile
- **WHEN** an authenticated customer edits their name or phone and saves
- **THEN** the new values persist and are used for checkout pre-fill on subsequent visits

#### Scenario: Address management
- **WHEN** the customer adds, edits, removes, or sets a default address on the profile page
- **THEN** the change is reflected in the saved-address list and at checkout

#### Scenario: Password change
- **WHEN** the customer submits a valid current password and a new password
- **THEN** the password is updated and other sessions are signed out
### Requirement: My orders page
The system SHALL provide a "My orders" page on the central accounts host showing the authenticated customer's orders across all vendor stores, including the guest order claimed at registration, with the vendor store identified per order.

#### Scenario: Cross-store order history
- **WHEN** the customer opens "My orders"
- **THEN** orders from every vendor storefront are listed, each identified by its vendor store

#### Scenario: Claimed guest order visible
- **WHEN** the customer's account was registered with the email of a previous guest order
- **THEN** that order appears in their order history
### Requirement: Account pages require customer authentication
The system SHALL restrict "My profile" and "My orders" to authenticated customer sessions. Unauthenticated visitors SHALL be presented with a sign-in view on the same page and SHALL see the protected content after authenticating.

#### Scenario: Unauthenticated access
- **WHEN** a visitor without a customer session opens "My profile" or "My orders"
- **THEN** the page shows a sign-in view instead of the protected content, and the content appears after signing in on that view

### Verification checklist

- [ ] My profile page — scenarios below stay green
- [ ] My orders page — scenarios below stay green
- [ ] Account pages require customer authentication — scenarios below stay green

