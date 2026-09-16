---
spec_id: application-service-unit-tests-007
title: Application Service Unit Tests
status: implemented
created: 2026-09-16
---

# Spec: Application Service Unit Tests (application-service-unit-tests-007)

## Purpose

Unit tests for Application-layer services (Cart, Order, Payment, Store, StoreProduct, StorefrontProduct) with mocked repositories and no infrastructure dependencies.

## Design

Migrated verbatim from `openspec/specs/application-service-unit-tests/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`application-service-unit-tests` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Application services are unit tested with mocked repositories
The Application-layer services SHALL have unit tests that exercise their business logic with mocked repository abstractions (`IRepository<T>`, `IUnitOfWork`) and service dependencies, with no database or HTTP infrastructure involved.

#### Scenario: Cart service business rules run against mock repositories
- **WHEN** CartService operations are exercised in a unit test with mocked repositories
- **THEN** the assertions verify service logic (item merging, totals, multi-tenant scoping) without a database

#### Scenario: Order service status transitions run against mock repositories
- **WHEN** OrderService status transitions are exercised with mocked repositories
- **THEN** valid transitions are applied and invalid transitions are rejected without a database

#### Scenario: Payment service flows run against mock repositories
- **WHEN** PaymentService payment flows are exercised with mocked repositories and gateway
- **THEN** payment outcomes (success, failure, idempotency) are asserted without a database

#### Scenario: Store and storefront services run against mock repositories
- **WHEN** StoreService, StoreProductService, and StorefrontProductService are exercised with mocked repositories
- **THEN** pricing, availability, and storefront product selection logic are asserted without a database

### Requirement: Application service unit tests have no infrastructure dependencies
The unit tests SHALL construct services with injected mocks only, so the tests run without a running database or HTTP server.

#### Scenario: Tests fail when a service needs real infrastructure
- **WHEN** a unit test constructs a service that requires a database connection or HTTP client instead of a mock
- **THEN** the test is refactored to inject mocks, keeping infrastructure out of unit tests

### Verification checklist

- [ ] Application services are unit tested with mocked repositories — scenarios below stay green
- [ ] Application service unit tests have no infrastructure dependencies — scenarios below stay green

