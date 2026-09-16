---
spec_id: managed-postgres-062
title: Managed Postgres
status: implemented
created: 2026-09-16
---

# Spec: Managed Postgres (managed-postgres-062)

## Purpose

# Managed PostgreSQL

Requirements for using Azure Database for PostgreSQL Flexible Server in production while keeping a local container for development.

## Design

Migrated verbatim from `openspec/specs/managed-postgres/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`managed-postgres` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

#### Scenario: Development still uses password auth
- **GIVEN** the API is started in development
- **WHEN** the DbContext opens a connection
- **THEN** authentication uses the container's generated credentials
- **AND** the Entra token path is not used

### Requirement: Health check works in both modes

The API health check for PostgreSQL SHALL report healthy in both development and production.

#### Scenario: Health check in development
- **GIVEN** the development stack is running
- **WHEN** `/health/live` is requested
- **THEN** the PostgreSQL check reports healthy

#### Scenario: Health check in production
- **GIVEN** the API is deployed in production
- **WHEN** `/health/live` is requested
- **THEN** the PostgreSQL check reports healthy using Entra ID authentication

### Verification checklist

- [ ] Managed Azure PostgreSQL in production — scenarios below stay green
- [ ] Local container for development — scenarios below stay green
- [ ] Identical connection injection — scenarios below stay green
- [ ] Entra ID authentication in production — scenarios below stay green
- [ ] Health check works in both modes — scenarios below stay green

