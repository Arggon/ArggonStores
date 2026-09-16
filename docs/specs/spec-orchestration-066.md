---
spec_id: orchestration-066
title: Orchestration
status: implemented
created: 2026-09-16
---

# Spec: Orchestration (orchestration-066)

## Purpose

# Orchestration

Requirements for the Aspire AppHost to manage the full application stack.

## Design

Migrated verbatim from `openspec/specs/orchestration/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`orchestration` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: AppHost Project
The solution SHALL include an Aspire AppHost project that references all application services.

#### Scenario: AppHost project exists
- **GIVEN** the ArggonStores solution
- **WHEN** I check `src/api/AppHost/AppHost.csproj`
- **THEN** it references `Aspire.Hosting.AppHost` package
- **AND** it references `ArggonStores.Api`, `ArggonStores.Application`, `ArggonStores.Infrastructure`, and `ArggonStores.Web` projects

#### Scenario: AppHost declares all resources
- **GIVEN** the AppHost is running
- **WHEN** I check `apphost.cs`
- **THEN** it declares Postgres, API, and Blazor resources
- **AND** API is added via `builder.AddProject<Projects.ArggonStores_Api>()`
- **AND** Blazor is added via `builder.AddProject<Projects.ArggonStores_Web>()`

### Requirement: PostgreSQL Resource
PostgreSQL SHALL be provisioned as an Azure Database for PostgreSQL Flexible Server in production and run as a local container in development, both managed by Aspire.

#### Scenario: Postgres starts as Aspire resource
- **GIVEN** `aspire start` is executed
- **WHEN** I check the dashboard resources
- **THEN** a "postgres" resource is listed and healthy
- **AND** in development it runs as a local container via `RunAsContainer()`
- **AND** it uses `WithDataVolume()` for persistence
- **AND** a "stores-db" database resource references it

#### Scenario: Postgres provisions as managed Azure resource
- **GIVEN** the AppHost is published or deployed
- **WHEN** I inspect the publish output
- **THEN** a `Microsoft.DBforPostgreSQL/flexibleServers` resource is declared
- **AND** the connection string contains no embedded credentials (Entra ID authentication)

### Requirement: Azure Container Apps deployment target
The AppHost SHALL declare an Azure Container Apps environment as the production deployment target for compute resources; the WASM POS SHALL be excluded from deployment and hosted on Azure Static Web Apps.

#### Scenario: ACA environment declared in AppHost
- **GIVEN** the AppHost Program.cs
- **WHEN** I read the resource declarations
- **THEN** an Azure Container Apps environment is declared via `builder.AddAzureContainerAppEnvironment("aca-env")`
- **AND** `api` is assigned to that environment with an external HTTP endpoint
- **AND** `pos` is excluded from the deployment manifest (`.ExcludeFromManifest()`)

#### Scenario: Local development topology unchanged
- **GIVEN** `aspire start` is executed
- **WHEN** the stack runs locally
- **THEN** the deployment target does not alter the local topology
- **AND** Postgres runs as a local container with pgAdmin
- **AND** the API listens on :5000 and the POS on :8080

### Requirement: Service References
Services SHALL reference their dependencies for automatic connection string injection.

#### Scenario: API receives connection string from Postgres
- **GIVEN** the AppHost references Postgres
- **WHEN** the API starts
- **THEN** `ConnectionStrings__DefaultConnection` is set with the Postgres connection string
- **AND** the same environment variable name is used in development (container) and production (Azure) modes

#### Scenario: Frontends discover API URL
- **GIVEN** the AppHost references API
- **WHEN** Blazor starts
- **THEN** it receives the API URL via `.WithReference(api)`

### Requirement: Dependency Ordering
Resources SHALL start in correct dependency order.

#### Scenario: Postgres starts before API
- **GIVEN** `aspire run` is executed
- **WHEN** I observe resource startup
- **THEN** Postgres reports healthy before API starts

#### Scenario: Frontends start after API
- **GIVEN** the API is running
- **WHEN** I observe resource startup
- **THEN** Blazor POS starts only after API is available

### Requirement: Docker Compose Removal
The project SHALL not depend on docker-compose for local development.

#### Scenario: Docker files removed
- **GIVEN** the change is complete
- **WHEN** I check the repo root
- **THEN** `docker-compose.yml` does not exist
- **AND** `docker-compose.override.yml` does not exist
- **AND** `AGENTS.md` contains no `docker compose` commands

### Requirement: Containerization via Aspire only
All compute resources SHALL be containerized and orchestrated via Aspire `AddProject<T>()`. No standalone Dockerfile or container config files SHALL exist in source projects.

#### Scenario: No standalone Dockerfiles in source projects
- **WHEN** I search the source tree (`src/`) for `Dockerfile`
- **THEN** zero matches are found

#### Scenario: No nginx container config in source projects
- **WHEN** I search the source tree (`src/`) for `nginx.conf`
- **THEN** zero matches are found

#### Scenario: AppHost declares projects via AddProject
- **GIVEN** the AppHost Program.cs
- **WHEN** I read the resource declarations
- **THEN** the API is added via `builder.AddProject<Projects.ArggonStores_Api>()`
- **AND** Blazor is added via `builder.AddProject<Projects.ArggonStores_Web>()`

### Verification checklist

- [ ] AppHost Project — scenarios below stay green
- [ ] PostgreSQL Resource — scenarios below stay green
- [ ] Azure Container Apps deployment target — scenarios below stay green
- [ ] Service References — scenarios below stay green
- [ ] Dependency Ordering — scenarios below stay green
- [ ] Docker Compose Removal — scenarios below stay green
- [ ] Containerization via Aspire only — scenarios below stay green

