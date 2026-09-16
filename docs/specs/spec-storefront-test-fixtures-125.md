---
spec_id: storefront-test-fixtures-125
title: Storefront Test Fixtures
status: implemented
created: 2026-09-16
---

# Spec: Storefront Test Fixtures (storefront-test-fixtures-125)

## Purpose

bUnit storefront tests repeatedly need storefront products, cart items, a cart-state mock with computed totals, and weight-entry interaction. When each test class builds its own, defaults drift (one suite's product is `$2.50`, another's `$3.00`) and a change to cart semantics breaks tests in waves. This capability defines shared, stateless builders and a cart-state mock factory — defined once in `tests/ArggonStores.Web.Tests/Common/StorefrontTestFixtures.cs` and reused across test classes — so product/item creation, tracked totals, and weight entry have one definition.

_This is a test-infrastructure spec; its "implementation" is the shared fixture code in `tests/ArggonStores.Web.Tests/StorefrontTestFixtures`._

_Migrated from `openspec/specs/storefront-test-fixtures/spec.md` (2026-09-16)._

## Synopsis

The test suite SHALL provide one shared product builder and one shared cart-item builder, each with sensible defaults and per-call overrides, returning a fresh instance per call. It SHALL provide a cart-state mock factory that binds a fresh `IStorefrontCartState` mock to a caller-owned tracked item list with `GetSubTotal`, `GetTaxTotal`, `GetTotal`, and `Items` computed from that list, optional `UpdateQuantity` semantics (absolute quantity, removal at zero or below, `OnChange` raised), with no shared state between tests. It SHALL provide a weight-entry helper that types a weight value into a rendered storefront weight input. A fixture misuse that cannot be satisfied (e.g. entering weight without a rendered input) SHALL fail the test rather than silently pass.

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

#### Scenario: Helper without a rendered modal fails the test

- **WHEN** a test calls the weight-entry helper without a rendered weight input in the cut
- **THEN** the helper SHALL fail (the input is not found) rather than silently doing nothing

### Verification checklist

- [ ] Shared product builder — scenarios below stay green
- [ ] Shared cart-item builder — scenarios below stay green
- [ ] Shared cart-state mock factory — scenarios below stay green
- [ ] Shared weight-entry helper — scenarios below stay green
