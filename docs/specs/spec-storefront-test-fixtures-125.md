---
spec_id: storefront-test-fixtures-125
title: Storefront Test Fixtures
status: implemented
created: 2026-09-16
---

# Spec: Storefront Test Fixtures (storefront-test-fixtures-125)

## Purpose

# Storefront Test Fixtures Specification

Shared, stateless builders and cart-state mock factory for storefront bUnit tests, so product/item creation, tracked cart totals, and weight-entry interaction are defined once and reused across test classes.

## Design

Migrated verbatim from `openspec/specs/storefront-test-fixtures/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-test-fixtures` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Shared product builder

The test suite SHALL provide a single shared builder that creates storefront products with sensible defaults and per-call overrides.

#### Scenario: Default unit product

- **WHEN** a test requests a product with no arguments
- **THEN** it receives a unit-type product named "Manzanas" priced at 2.5m with 13% tax, in stock

#### Scenario: Customized product

- **WHEN** a test requests a product with explicit id, name, price, stock, unit type, or tax rate
- **THEN** the returned product reflects those values and each call returns a new instance

### Requirement: Shared cart-item builder

The test suite SHALL provide a single shared builder that creates cart items with sensible defaults and per-call overrides.

#### Scenario: Default weight item

- **WHEN** a test requests a cart item with no arguments
- **THEN** it receives a weight-type item named "Manzanas" with quantity 0.5m and 13% tax

#### Scenario: Customized item

- **WHEN** a test requests a cart item with explicit id, name, price, quantity, unit type, or stock
- **THEN** the returned item reflects those values and each call returns a new instance

### Requirement: Shared cart-state mock factory

The test suite SHALL provide a factory that creates a fresh `IStorefrontCartState` mock bound to a caller-owned tracked item list with computed totals.

#### Scenario: Computed totals

- **WHEN** a test creates a mock from a tracked list containing items
- **THEN** `GetSubTotal`, `GetTaxTotal`, and `GetTotal` return values computed from that list, and `Items` returns the list contents

#### Scenario: Quantity update semantics

- **WHEN** a test enables update semantics and the code under test calls `UpdateQuantity`
- **THEN** the tracked list is updated (absolute quantity, removal at zero or below) and `OnChange` is raised

#### Scenario: Isolation between tests

- **WHEN** two tests create mocks from their own lists
- **THEN** neither mock shares state with the other and parallel execution does not leak items, totals, or events

### Requirement: Shared weight-entry helper

The test suite SHALL provide a helper that enters a weight value into the storefront weight input.

#### Scenario: Modal weight entry

- **WHEN** a test calls the helper with a rendered weight modal and a weight string
- **THEN** the weight input reflects the entered value

### Verification checklist

- [ ] Shared product builder — scenarios below stay green
- [ ] Shared cart-item builder — scenarios below stay green
- [ ] Shared cart-state mock factory — scenarios below stay green
- [ ] Shared weight-entry helper — scenarios below stay green

