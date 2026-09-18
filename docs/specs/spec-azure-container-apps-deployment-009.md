---
spec_id: azure-container-apps-deployment-009
title: Azure Container Apps Deployment
status: implemented
created: 2026-09-16
---

# Spec: Azure Container Apps Deployment (azure-container-apps-deployment-009)

## Purpose

The stack needs a repeatable path to production that does not depend on hand-built infrastructure artifacts: `aspire deploy` provisions the Azure environment (Container Apps, registry, identity, managed PostgreSQL) directly from the AppHost resource model. Scope: the AppHost's deploy-time declarations (`aspire/ArggonStores.AppHost/Program.cs`) and what a deployment produces. Invariants: production configuration enters only through deploy-time parameters (never baked-in development fallbacks), production never receives demo seed data, and the local development topology is untouched by deployment concerns.

## Synopsis

The AppHost declares an Azure Container Apps environment (`aca-env`); a deploy provisions the environment, container registry, and managed identity automatically, deploys `api` as a container app with an external HTTPS endpoint (scale 0–10 replicas), and provisions PostgreSQL as the managed Azure database owned by `managed-postgres-062`. The Blazor POS is excluded from the deployment manifest and is hosted on Azure Static Web Apps, with its origin reaching the API as the `pos-origin` CORS parameter resolved from the live SWA resource on every run. All secrets and environment values (`Jwt__Secret`, MercadoPago application credentials, seed credentials, `Database__AutoMigrate`/`Database__SeedData`) are supplied as Aspire parameters at deploy time; production runs with `db-automigrate=true` and `db-seeddata=false` so the schema is created but no demo data is seeded. Non-interactive deployments (CI) fail with a clear error when a required parameter is missing rather than prompting — the CI-side parameter contract is owned by `ci-deployment-032`. Outside Development the API pins `ASPNETCORE_URLS=http://+:8080` so the process binds the ACA ingress target port; without the pin the app binds :5000 and health probes fail.

## Acceptance criteria

### Requirement: Deploy to Azure Container Apps

The stack SHALL be deployable to Azure Container Apps via `aspire deploy` (authenticated to Azure), provisioning the environment, registry, identity, database, and compute resources automatically.

#### Scenario: aspire deploy provisions the ACA stack

- **GIVEN** the AppHost declares an Azure Container Apps environment
- **WHEN** `aspire deploy` is executed with Azure authentication
- **THEN** an Azure Container Apps environment is provisioned
- **AND** an Azure Container Registry and managed identity are provisioned
- **AND** PostgreSQL is provisioned as a managed Azure Database for PostgreSQL Flexible Server
- **AND** `api` is deployed as a container app in the environment
- **AND** `pos` is excluded from the deployment manifest (`.ExcludeFromManifest()`)

#### Scenario: Deployed services are reachable

- **GIVEN** the deployment has completed
- **WHEN** I open the deployment URLs reported by the CLI
- **THEN** the API is reachable over HTTPS
- **AND** the POS storefront is reachable over HTTPS on its Static Web Apps origin
- **AND** the API allows the SWA origin via the `pos-origin` CORS parameter
- **AND** the deployed storefront serves `appsettings.Production.json` with `ApiBaseUrl` pointing to the deployed API

#### Scenario: Missing parameters fail the deployment instead of prompting

- **GIVEN** a non-interactive deploy (CI) that is missing a required parameter value
- **WHEN** `aspire deploy --non-interactive` runs
- **THEN** the deployment fails with a clear error instead of waiting for interactive input
- **AND** the CI-side resolution of those parameters is owned by `ci-deployment-032`

### Requirement: External HTTP endpoints

The `api` compute resource SHALL be exposed with an external HTTP endpoint so it is publicly reachable from the browser, upgraded to HTTPS in the deployed environment.

#### Scenario: API endpoint is external

- **GIVEN** the AppHost resource declarations
- **WHEN** I check the `api` project
- **THEN** it uses `WithExternalHttpEndpoints()`
- **AND** the HTTP endpoint is upgraded to HTTPS in the deployed environment

#### Scenario: Container binds the ACA ingress port outside Development

- **WHEN** the AppHost runs in a non-Development environment
- **THEN** the API is pinned to `ASPNETCORE_URLS=http://+:8080` because ACA maps the endpoint to container port 8080
- **AND** without the pin the app would fall back to binding :5000 and the ACA health probes would fail

### Requirement: Production configuration via parameters

Production secrets and environment configuration SHALL be supplied through Aspire parameters at deploy time and SHALL NOT be baked into the AppHost as development fallback values; the CORS `pos-origin` parameter SHALL be resolved from the live Static Web Apps resource on every run.

#### Scenario: Secrets resolve from parameters

- **GIVEN** the AppHost declares parameters for `Jwt:Secret`, Mercado Pago keys, seed credentials, and service base URLs
- **WHEN** `aspire deploy` runs
- **THEN** the deployed API receives their values from the supplied parameters
- **AND** `pos-origin` is resolved from the SWA resource's default hostname
- **AND** no development fallback values (e.g., `dev-secret-12345`, `http://localhost:5000`, `http://localhost:8080`) are deployed

#### Scenario: Deployment parameters are frozen in the deployment state

- **GIVEN** a deploy has completed once
- **WHEN** parameter values are changed via `Parameters__*` env vars or `aspire secret set` and the deploy re-runs
- **THEN** the values frozen in `~/.aspire/deployments/<hash>/production.json` are reused
- **AND** the deployment state file must be edited directly to change parameter values

#### Scenario: Development fallbacks remain local-only

- **GIVEN** `aspire start` is executed without parameters
- **WHEN** the stack runs locally
- **THEN** the development fallback values are used only in the local topology

#### Scenario: Optional infrastructure parameters are omitted when unset

- **GIVEN** the optional Data Protection (`dataprotection-blob-uri`, `dataprotection-keyvault-key-id`) and trusted-proxy (`forwarded-headers-known-networks`) parameters are not configured
- **WHEN** the AppHost runs
- **THEN** no corresponding environment variable is injected and the API falls back to its default in-memory/file-system key ring
- **AND** a local run never fails or prompts for the unset optional parameters

### Requirement: Production seed data disabled

The production deployment SHALL create the database schema but SHALL NOT seed demo data: seeder categories, products, inventory, and users SHALL NOT be created in the production database.

#### Scenario: No demo data in production

- **GIVEN** a production deployment with `db-automigrate=true` and `db-seeddata=false`
- **WHEN** `aspire deploy` completes
- **THEN** the database schema exists
- **AND** no seeder catalog data (categories, products, inventory) exists in the production database

#### Scenario: Development seeding unchanged

- **GIVEN** local development via `aspire start`
- **WHEN** the stack runs locally
- **THEN** seeding behavior is unchanged (development values apply)

### Requirement: CI deployments resolve parameters from the environment

CI deployments SHALL resolve Azure settings and AppHost parameters from environment variables on every run; deployment-state caching SHALL NOT be used in CI, so parameter values are never frozen between runs.

#### Scenario: Fresh parameter resolution in CI

- **GIVEN** a CI runner without cached deployment state
- **WHEN** `aspire deploy` runs with `Parameters__*` and `Azure__*` environment variables
- **THEN** all parameter values are resolved from the supplied environment variables
- **AND** no values from previous runs are reused

### Verification checklist

- [ ] Deploy to Azure Container Apps — run `aspire deploy` and confirm the ACA environment, registry, identity, managed PostgreSQL resource, and the `api` container app exist, with no `pos` resource in the manifest
- [ ] External HTTP endpoints — `aspire/ArggonStores.AppHost/Program.cs` configures `WithExternalHttpEndpoints()` on `api` and pins `ASPNETCORE_URLS=http://+:8080` outside Development; deployed health probes pass
- [ ] Production configuration via parameters — deployed configuration contains parameter-supplied values and no `dev-secret-12345`/localhost fallbacks; unset optional parameters inject nothing
- [ ] Production seed data disabled — after deploy, the schema exists and seeder tables contain no demo rows
- [ ] CI deployments resolve parameters from the environment — two consecutive CI deploys with different `Parameters__*` values each observe their own values

*Migrated from `openspec/specs/azure-container-apps-deployment/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
