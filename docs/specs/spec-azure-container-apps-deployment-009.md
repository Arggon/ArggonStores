---
spec_id: azure-container-apps-deployment-009
title: Azure Container Apps Deployment
status: implemented
created: 2026-09-16
---

# Spec: Azure Container Apps Deployment (azure-container-apps-deployment-009)

## Purpose

# Azure Container Apps Deployment

Requirements for deploying the stack to Azure Container Apps via `aspire deploy`, provisioning infrastructure automatically and keeping production configuration out of the AppHost code.

## Design

Migrated verbatim from `openspec/specs/azure-container-apps-deployment/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`azure-container-apps-deployment` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Requirement: External HTTP endpoints

The `api` compute resource SHALL be exposed with an external HTTP endpoint so it is publicly reachable from the browser, upgraded to HTTPS in the deployed environment.

#### Scenario: API endpoint is external

- **GIVEN** the AppHost resource declarations
- **WHEN** I check the `api` project
- **THEN** it uses `WithExternalHttpEndpoints()`
- **AND** the HTTP endpoint is upgraded to HTTPS in the deployed environment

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

- [ ] Deploy to Azure Container Apps — scenarios below stay green
- [ ] External HTTP endpoints — scenarios below stay green
- [ ] Production configuration via parameters — scenarios below stay green
- [ ] Production seed data disabled — scenarios below stay green
- [ ] CI deployments resolve parameters from the environment — scenarios below stay green

