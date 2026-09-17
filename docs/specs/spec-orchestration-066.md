---
spec_id: orchestration-066
title: Orchestration
status: implemented
created: 2026-09-16
---

# Spec: Orchestration (orchestration-066)

## Purpose

Developers must be able to run the whole stack with one command and no hand-maintained container files; Aspire is the single orchestration layer for local development, publish, and deploy. Scope: the AppHost project (`aspire/ArggonStores.AppHost/Program.cs`) — resource declarations, service references, dependency ordering, and the absence of docker-compose/standalone Dockerfiles. Invariants: one resource model serves both the local container topology and the Azure deployment; a dependency that never becomes healthy blocks the resources that depend on it instead of letting them start broken.

## Synopsis

The AppHost project references the API and Blazor WASM projects and declares PostgreSQL, `api`, and `pos` resources via `AddProject<T>()`. PostgreSQL runs as a local container (data volume, pgAdmin) in development and provisions as the managed Azure database owned by `managed-postgres-062` on publish/deploy; compute deploys to an Azure Container Apps environment with `pos` excluded from the manifest (hosted on Static Web Apps). Services reference their dependencies so connection strings and URLs are injected automatically (`ConnectionStrings__DefaultConnection` for the API, the API endpoint URL for Blazor), and `WaitFor` ordering starts Postgres before the API and the API before the POS — with HTTP health checks (`/health/ready` for the API, `/` for the POS) surfacing waiting resources in the dashboard. Docker Compose files are absent, and no source project carries a standalone Dockerfile or nginx config.

## Acceptance criteria

### Requirement: AppHost Project
The solution SHALL include an Aspire AppHost project that references all application services.

#### Scenario: AppHost project exists
- **GIVEN** the ArggonStores solution
- **WHEN** I check `aspire/ArggonStores.AppHost/AppHost.csproj`
- **THEN** it is an Aspire AppHost project
- **AND** it references the `ArggonStores.Api` and `ArggonStores.Web` projects

#### Scenario: AppHost declares all resources
- **GIVEN** the AppHost source
- **WHEN** I check `aspire/ArggonStores.AppHost/Program.cs`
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
Services SHALL reference their dependencies for automatic connection string and URL injection.

#### Scenario: API receives connection string from Postgres
- **GIVEN** the AppHost references Postgres
- **WHEN** the API starts
- **THEN** `ConnectionStrings__DefaultConnection` is set with the Postgres connection string
- **AND** the same environment variable name is used in development (container) and production (Azure) modes

#### Scenario: Frontends discover API URL
- **GIVEN** the AppHost references API
- **WHEN** Blazor starts
- **THEN** it receives the API URL via `.WithReference(api)` and resolves it from the injected endpoint variable (`services__api__http__0`)

### Requirement: Dependency Ordering
Resources SHALL start in correct dependency order, and a dependency that never becomes healthy SHALL block its dependents instead of letting them start broken.

#### Scenario: Postgres starts before API
- **GIVEN** `aspire run` is executed
- **WHEN** I observe resource startup
- **THEN** Postgres reports healthy before API starts (the API `WaitFor`s the `stores-db` database resource)

#### Scenario: Frontends start after API
- **GIVEN** the API is running
- **WHEN** I observe resource startup
- **THEN** Blazor POS starts only after API is available (`WaitFor(api)` with a `/` HTTP health check)

#### Scenario: Dependency failure blocks startup
- **GIVEN** a resource whose dependency fails to become healthy (e.g., Postgres never reports healthy)
- **WHEN** the dependent resource is scheduled to start
- **THEN** it stays in the waiting state and does not start against the failed dependency

### Requirement: Docker Compose Removal
The project SHALL not depend on docker-compose for local development.

#### Scenario: Docker files removed
- **GIVEN** the repository root
- **WHEN** I check for compose files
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

- [ ] AppHost Project — `aspire/ArggonStores.AppHost/AppHost.csproj` references `ArggonStores.Api` and `ArggonStores.Web`; `Program.cs` declares postgres, api, pos via `AddProject<T>`
- [ ] PostgreSQL Resource — `aspire start` dashboard shows a healthy postgres container with data volume and pgAdmin; publish output declares the managed Azure PostgreSQL server resource (contract owned by `managed-postgres-062`)
- [ ] Azure Container Apps deployment target — `Program.cs` contains `AddAzureContainerAppEnvironment("aca-env")` and `pos` carries `.ExcludeFromManifest()`
- [ ] Service References — API receives `ConnectionStrings__DefaultConnection`; Blazor resolves the API URL via `WithReference(api)`/`services__api__http__0`
- [ ] Dependency Ordering — startup order postgres → api → pos with `WaitFor`; stopping Postgres leaves the API waiting rather than crash-looping
- [ ] Docker Compose Removal — no compose files at the repo root; `AGENTS.md` has no `docker compose` commands
- [ ] Containerization via Aspire only — `grep -r "Dockerfile\|nginx.conf" src/` returns nothing

*Migrated from `openspec/specs/orchestration/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
