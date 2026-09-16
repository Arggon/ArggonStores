---
spec_id: managed-postgres-062
title: Managed Postgres
status: implemented
created: 2026-09-16
---

# Spec: Managed Postgres (managed-postgres-062)

## Purpose

Production needs a managed, HA-capable PostgreSQL with identity-based access; local development needs a zero-setup database that works without an Azure subscription. The same AppHost resource model must serve both: `RunAsContainer()` switches the single `postgres` resource between a local container (dev) and Azure Database for PostgreSQL Flexible Server (publish/deploy). Invariants: the API reads its connection under the same key (`ConnectionStrings__DefaultConnection`) in both modes, production connections carry no embedded credentials, and `RunAsContainer()` is never removed — deploy-time provisioning semantics depend on it.

## Synopsis

A publish/deploy declares a `Microsoft.DBforPostgreSQL/flexibleServers` resource and creates the `stores` database on first deployment, while `aspire start` runs PostgreSQL as a local container with a data volume and pgAdmin and never attempts Azure provisioning. The connection is injected as `ConnectionStrings__DefaultConnection` (Npgsql key=value format) in both modes, so the API needs no environment-specific configuration. In production the connection string contains no username or password and `EnrichAzureNpgsqlDbContext` obtains an Entra-issued token per connection; in development the container's generated credentials are used and the Entra path is not activated. An unreachable database fails the PostgreSQL health check (endpoint contract owned by `api-health-checks-004`).

## Acceptance criteria

### Requirement: Managed Azure PostgreSQL in production

Production SHALL use an Azure Database for PostgreSQL Flexible Server provisioned by Aspire, not a locally hosted container.

#### Scenario: Publish declares Flexible Server
- **GIVEN** the AppHost is published
- **WHEN** I inspect the publish output
- **THEN** a `Microsoft.DBforPostgreSQL/flexibleServers` resource is declared
- **AND** no local Postgres container is declared for production

#### Scenario: Databases created on first deployment
- **GIVEN** the AppHost declares a `stores-db` database
- **WHEN** the Flexible Server is provisioned for the first time
- **THEN** the `stores` database is created on the server

### Requirement: Local container for development

Local development SHALL run PostgreSQL as a container without requiring an Azure subscription, provisioning, or authentication.

#### Scenario: Dev starts without Azure
- **GIVEN** `aspire start` is executed without Azure credentials
- **WHEN** the application stack starts
- **THEN** a Postgres container resource is running and healthy
- **AND** no Azure resource provisioning is attempted

#### Scenario: Dev persistence preserved
- **GIVEN** the development Postgres container
- **WHEN** it restarts
- **THEN** data persists via a data volume

#### Scenario: Dev admin tooling available
- **GIVEN** the development Postgres container
- **WHEN** the developer opens the dashboard
- **THEN** pgAdmin is available for the Postgres resource

#### Scenario: RunAsContainer is load-bearing for both modes
- **GIVEN** the `postgres` resource in `aspire/ArggonStores.AppHost/Program.cs`
- **WHEN** the resource is declared
- **THEN** it keeps `.RunAsContainer()` — removing it breaks local container execution and the deploy-time provisioning semantics that depend on it
- **AND** a change that removes it fails review

### Requirement: Identical connection injection

The database connection SHALL be injected into the API under the same environment variable in both development and production.

#### Scenario: Same connection name in both modes
- **GIVEN** the API is started in development
- **AND** the API is deployed in production
- **WHEN** the API reads its configuration
- **THEN** `ConnectionStrings__DefaultConnection` is set in both cases
- **AND** the connection string uses Npgsql key=value format in both cases

### Requirement: Entra ID authentication in production

Production connections SHALL authenticate with Microsoft Entra ID, without plaintext credentials embedded in the connection string.

#### Scenario: No credentials in production connection string
- **GIVEN** the Flexible Server connection string for production
- **WHEN** I inspect the injected value
- **THEN** it contains host and database name
- **AND** it contains no `Username` or `Password` values

#### Scenario: API authenticates with token provider
- **GIVEN** the API is deployed in production
- **WHEN** the DbContext opens a connection
- **THEN** authentication succeeds using an Entra-issued token
- **AND** no password is stored in application configuration

#### Scenario: Entra enrichment only activates without embedded credentials
- **GIVEN** `EnrichAzureNpgsqlDbContext<PosDbContext>()` in the API's `Program.cs`
- **WHEN** the injected connection string contains no credentials
- **THEN** the Entra token-provider path activates
- **AND** a connection string that does embed credentials would bypass the Entra path — such a configuration is a deployment defect

#### Scenario: Development still uses password auth
- **GIVEN** the API is started in development
- **WHEN** the DbContext opens a connection
- **THEN** authentication uses the container's generated credentials
- **AND** the Entra token path is not used

### Requirement: Health check works in both modes

The API health check for PostgreSQL SHALL report healthy in both development and production; an unreachable database SHALL fail the check. The endpoint partitioning and failure semantics are owned by `api-health-checks-004`.

#### Scenario: Health check in development
- **GIVEN** the development stack is running
- **WHEN** `/health/live` is requested
- **THEN** the PostgreSQL check reports healthy

#### Scenario: Health check in production
- **GIVEN** the API is deployed in production
- **WHEN** `/health/live` is requested
- **THEN** the PostgreSQL check reports healthy using Entra ID authentication

#### Scenario: Unreachable database fails the check
- **WHEN** PostgreSQL is not accepting connections
- **THEN** the PostgreSQL check reports unhealthy and the endpoint responds 503 (per `api-health-checks-004`)

### Verification checklist

- [ ] Managed Azure PostgreSQL in production — `aspire publish` output contains `Microsoft.DBforPostgreSQL/flexibleServers` and the `stores` database, with no production container declaration
- [ ] Local container for development — `aspire start` without Azure credentials shows a healthy postgres container with a data volume and pgAdmin; `RunAsContainer()` present in `Program.cs`
- [ ] Identical connection injection — both modes inject `ConnectionStrings__DefaultConnection` in Npgsql format
- [ ] Entra ID authentication in production — production connection string has host+database only; dev uses container credentials; `EnrichAzureNpgsqlDbContext` is configured unconditionally and activates on credential-free strings
- [ ] Health check works in both modes — `/health/live` healthy in dev and prod; stopping PostgreSQL yields 503

*Migrated from `openspec/specs/managed-postgres/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
