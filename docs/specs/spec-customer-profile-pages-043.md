---
spec_id: customer-profile-pages-043
title: Customer Profile Pages
status: implemented
created: 2026-09-16
---

# Spec: Customer Profile Pages (customer-profile-pages-043)

## Purpose

Central account pages for the authenticated shopper: profile editing, saved-address management, password change, and cross-store order history, restricted to customer sessions. Scope: `Pages/Account/MyProfile.razor`, `Pages/Account/MyOrders.razor`, and the shared `CustomerAuthGate` component. Customer session lifecycle and token handling are owned by `customer-session-044`; the API-side account endpoints by `customer-accounts-041`. Invariant: guests never trigger account API calls — the gate decides before any data loads.

## Synopsis

The account pages (`/account/profile`, `/account/orders`) SHALL render their protected content inside a `CustomerAuthGate` that bootstraps the customer session from the refresh cookie and, for guests, shows an inline sign-in panel on the same page — no redirect; after signing in there, the protected content renders in place. The profile page SHALL let the customer update name/phone, change password (server-side signing out other sessions), and manage saved addresses (add, edit, remove, set default), with a guard against double-submission while a save is in flight. The orders page SHALL list the customer's orders across all vendor stores, identified by store name/subdomain, paginated 10 per page with a "load more" control. WHEN an account API call fails, the page SHALL show an inline, test-identified error message — the API-provided message for `CustomerApiException` (e.g. wrong current password), a generic retry message for other failures — and SHALL NOT lose the user's entered data. WHEN the address list fails to load, the page SHALL show the error and an empty list rather than a broken render.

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

#### Scenario: Profile update fails
- **WHEN** the profile or password update request fails (e.g. the current password is wrong, or the API is unreachable)
- **THEN** an inline error message is shown in the affected section — the API-provided message for `CustomerApiException`, a generic "try again" message otherwise
- **AND** the entered field values are preserved and the submit button is re-enabled

#### Scenario: Address list fails to load
- **WHEN** loading the saved addresses fails
- **THEN** the address list shows the empty-list presentation plus an inline "could not load addresses" error
- **AND** the rest of the profile page remains usable

### Requirement: My orders page
The system SHALL provide a "My orders" page on the central accounts host showing the authenticated customer's orders across all vendor stores, including the guest order claimed at registration, with the vendor store identified per order.

#### Scenario: Cross-store order history
- **WHEN** the customer opens "My orders"
- **THEN** orders from every vendor storefront are listed, each identified by its vendor store

#### Scenario: Claimed guest order visible
- **WHEN** the customer's account was registered with the email of a previous guest order
- **THEN** that order appears in their order history

#### Scenario: Order page fails to load
- **WHEN** the orders query fails
- **THEN** an inline "could not load orders" error is shown
- **AND** already-loaded orders and the "load more" control remain visible

### Requirement: Account pages require customer authentication
The system SHALL restrict "My profile" and "My orders" to authenticated customer sessions. Unauthenticated visitors SHALL be presented with a sign-in view on the same page and SHALL see the protected content after authenticating.

#### Scenario: Unauthenticated access
- **WHEN** a visitor without a customer session opens "My profile" or "My orders"
- **THEN** the page shows a sign-in view instead of the protected content, and the content appears after signing in on that view

#### Scenario: Guest does not trigger account API calls
- **WHEN** an unauthenticated visitor opens either account page
- **THEN** no account/profile/address/order API request is issued on their behalf (the gate short-circuits before data loads)

#### Scenario: Inline sign-in fails
- **WHEN** the visitor submits wrong credentials in the gate's sign-in panel
- **THEN** an inline error is shown in the panel and the visitor stays on the same page
- **AND** after a successful sign-in the protected content renders without a navigation reload

### Verification checklist

- [ ] My profile page — scenarios below stay green
- [ ] My orders page — scenarios below stay green
- [ ] Account pages require customer authentication — scenarios below stay green

