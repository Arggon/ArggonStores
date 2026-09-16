---
spec_id: postgresql-testcontainers-082
title: Postgresql Testcontainers
status: implemented
created: 2026-09-16
---

# Spec: Postgresql Testcontainers (postgresql-testcontainers-082)

## Purpose

The EF InMemory provider is not a database: it cannot emulate PostgreSQL-only behavior (`ILike` case-insensitive search, `ExecuteUpdateAsync`, database-enforced unique indexes), which historically forced tests to be skipped and production code to carry provider workarounds. This spec scopes the integration-test database strategy: one shared PostgreSQL 16 Testcontainers container, one isolated database per test class, shared factory and seed infrastructure — so every integration test runs against the real engine and no test is skipped for provider reasons. The unit-test layer above it is owned by `spec_id` application-service-unit-tests-007; Docker must be running for the suite (a missing Docker daemon fails container startup).

*Provenance: migrated from `openspec/specs/postgresql-testcontainers/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

All integration tests SHALL run against a single shared PostgreSQL 16 container started lazily by Testcontainers, with each test class getting its own database (`PostgreSqlDatabaseFixture`) and per-test isolation via transaction scopes or CASCADE truncation, so classes run in parallel without sharing data. Test classes SHALL reuse the shared `IntegrationTestFactory` registration and the shared seed builder (`TestDataBuilder`) instead of local duplicates. Production code SHALL contain no InMemory-driven branching — `MarketplaceSearchRepository` always uses `EF.Functions.ILike`, and webhook dedup is enforced by the database unique index on `(Provider, ProviderReference)`. The `Microsoft.EntityFrameworkCore.InMemory` package SHALL be absent from the test project and no test SHALL carry a `Skip` for provider limitations.

## Acceptance criteria

### Requirement: Integration tests run against a real PostgreSQL container
All integration tests SHALL run against a real PostgreSQL container provided by Testcontainers instead of the EF InMemory provider.

#### Scenario: Testcontainers provides a PostgreSQL 16 container
- **WHEN** a test class requires database access
- **THEN** a shared PostgreSQL 16 container is started via Testcontainers and reused across test classes

#### Scenario: Product search with ILike runs against real PostgreSQL
- **WHEN** the product search tests that use `EF.Functions.ILike` execute
- **THEN** they run against the real PostgreSQL container and assert on case-insensitive search results

#### Scenario: UpsertCart update runs against real PostgreSQL
- **WHEN** the UpsertCart update test that exercises the `RemoveRange` + re-add pattern executes
- **THEN** it runs against the real PostgreSQL container in its dedicated test class

#### Scenario: Cart update persists items against a relational database
- **WHEN** a customer updates an existing cart on a relational database
- **THEN** the cart and its replacement items are persisted correctly
- **AND** the update returns the updated cart with the new items

#### Scenario: No integration test class uses the EF InMemory provider
- **WHEN** `dotnet test` runs the full integration suite
- **THEN** every integration test class runs against the real PostgreSQL container
- **AND** no test class configures the `DbContext` with `UseInMemoryDatabase`

### Requirement: One isolated database per test class
Each test class SHALL run against its own isolated PostgreSQL database on the shared container, and classes SHALL be able to run in parallel without sharing data.

#### Scenario: Isolated database per class
- **WHEN** a test class runs
- **THEN** it connects to a database created for that class
- **AND** no other test class shares that database

#### Scenario: Per-class parallel execution
- **WHEN** the suite runs
- **THEN** distinct test classes execute in parallel
- **AND** the data each class sees is isolated from every other class

#### Scenario: Data is reset between tests in a class
- **WHEN** two test methods in the same class run sequentially
- **THEN** the second test does not observe mutations left by the first

### Requirement: Shared test infrastructure
The suite SHALL provide a shared base factory and a shared seed builder so test classes do not duplicate dependency registration or seed data.

#### Scenario: Base factory registers dependencies once
- **WHEN** a test class starts
- **THEN** it reuses a shared factory that registers the `DbContext` and repositories once
- **AND** only the database provider / connection differs per class

#### Scenario: Shared seed builder
- **WHEN** a test class seeds data
- **THEN** it uses the shared seed builder instead of a class-local duplicate
- **AND** the same known entities (stores, categories, products, prices, inventory) are produced consistently across classes

### Requirement: No production code driven by the InMemory provider
Production code SHALL NOT contain provider-conditional branches or workarounds added solely to satisfy the InMemory provider.

#### Scenario: Marketplace name filter uses the ILike path only
- **WHEN** `MarketplaceSearchRepository` applies a name filter
- **THEN** it always uses the `EF.Functions.ILike` path
- **AND** it does not branch on `Database.IsRelational()`

#### Scenario: Webhook dedup enforced by the database
- **WHEN** a duplicate webhook notification is processed
- **THEN** the database unique index on `(Provider, ProviderReference)` rejects the duplicate with a unique-constraint error
- **AND** no test-side repository emulates the dedup behavior

#### Scenario: Fixture used before initialization fails loudly
- **WHEN** a test reads the connection string before the class fixture has created its database
- **THEN** an `InvalidOperationException` is thrown naming the uninitialized fixture, instead of a cryptic connection failure

#### Scenario: Missing Docker daemon fails container startup
- **WHEN** the integration suite runs without a reachable Docker daemon
- **THEN** the shared container fails to start and the affected tests error at fixture initialization with the Testcontainers startup error
- **AND** no test silently passes or is skipped because the database is unavailable

### Requirement: EF InMemory provider removed
The `Microsoft.EntityFrameworkCore.InMemory` package SHALL be removed from the test project.

#### Scenario: No InMemory package reference
- **WHEN** the test project dependencies are inspected
- **THEN** it does not reference `Microsoft.EntityFrameworkCore.InMemory`
- **AND** no test class configures the `DbContext` with `UseInMemoryDatabase`

### Requirement: No test skipped due to provider limitations
The suite SHALL have no test skipped because the InMemory provider cannot emulate PostgreSQL behavior.

#### Scenario: All provider-limited tests are un-skipped
- **WHEN** `dotnet test` runs the full suite
- **THEN** the previously provider-limited tests execute and pass against the real PostgreSQL container
- **AND** no test carries a `Skip` reason that mentions provider limitations

### Verification checklist

- [ ] Integration tests run against a real PostgreSQL container — scenarios below stay green
- [ ] One isolated database per test class — scenarios below stay green
- [ ] Shared test infrastructure — scenarios below stay green
- [ ] No production code driven by the InMemory provider — scenarios below stay green
- [ ] EF InMemory provider removed — scenarios below stay green
- [ ] No test skipped due to provider limitations — scenarios below stay green

