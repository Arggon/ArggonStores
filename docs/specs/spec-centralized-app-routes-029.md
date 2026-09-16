---
spec_id: centralized-app-routes-029
title: Centralized App Routes
status: implemented
created: 2026-09-16
---

# Spec: Centralized App Routes (centralized-app-routes-029)

## Purpose

When programmatic navigation targets are raw URL literals scattered across components, layouts, guards, and services, renaming a route becomes a repo-wide string hunt — and a missed literal is a broken link discovered by a user. This capability centralizes every in-app navigation target used by programmatic navigation in one definitions file (`AppRoutes.cs`), so a route change is a single edit.

_Migrated from `openspec/specs/centralized-app-routes/spec.md` (2026-09-16)._

## Synopsis

Every in-app navigation target used by programmatic navigation (`NavigateTo`) SHALL be defined as a named constant in a single central location, and components, layouts, route guards, and client services SHALL reference those constants instead of raw URL string literals when navigating programmatically. Introducing or changing the constants SHALL NOT alter any navigation destination or query-string format, including search-parameterized marketplace URLs.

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

#### Scenario: Unknown route renders the not-found page
- **WHEN** a user requests a URL that matches no route
- **THEN** the app SHALL render the not-found page instead of a blank screen

#### Scenario: Referencing an undefined route constant fails the build
- **WHEN** a component references a route constant that does not exist in the central definitions
- **THEN** the compilation fails with an error at build time
- **AND** no broken navigation target can reach a deployed build

### Verification checklist

- [ ] In-app navigation targets are defined in one place — scenarios below stay green
- [ ] Route constants preserve existing destinations — scenarios below stay green
