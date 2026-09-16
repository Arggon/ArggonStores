---
spec_id: centralized-app-routes-029
title: Centralized App Routes
status: implemented
created: 2026-09-16
---

# Spec: Centralized App Routes (centralized-app-routes-029)

## Purpose

# centralized-app-routes Specification

Ensures every in-app navigation target used by programmatic navigation is defined exactly once in central route definitions, so route changes require a single edit and no raw URL literals are scattered across components, layouts, guards, and services.

## Design

Migrated verbatim from `openspec/specs/centralized-app-routes/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`centralized-app-routes` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: In-app navigation targets are defined in one place
Every in-app navigation target used by programmatic navigation (`NavigateTo`) SHALL be defined as a named constant in a single central location. Components, layouts, route guards, and client services SHALL reference these constants instead of raw URL string literals when navigating programmatically.

#### Scenario: Login redirects use the central definition
- **WHEN** any part of the app redirects an unauthenticated user to the login screen
- **THEN** the destination is taken from the central route definitions
- **AND** no hardcoded login URL literal appears outside that location

#### Scenario: Renaming a route requires a single edit
- **GIVEN** a route path changes
- **WHEN** the developer updates its central constant
- **THEN** all programmatic navigations follow the new path without further edits

### Requirement: Route constants preserve existing destinations
Introducing central route constants SHALL NOT change any existing navigation destination or query-string format, including search-parameterized marketplace URLs.

#### Scenario: Marketplace search navigation unchanged
- **WHEN** a user submits a search from the marketplace home page
- **THEN** navigation goes to the same stores listing URL shape including the encoded search term as before

### Verification checklist

- [ ] In-app navigation targets are defined in one place — scenarios below stay green
- [ ] Route constants preserve existing destinations — scenarios below stay green

