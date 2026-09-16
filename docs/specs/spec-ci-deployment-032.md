---
spec_id: ci-deployment-032
title: CI Deployment
status: implemented
created: 2026-09-16
---

# Spec: CI Deployment (ci-deployment-032)

## Purpose

# CI Deployment

Requirements for deploying the stack to Azure from CI: when deployments run, how they authenticate, where production values come from, how the WASM storefront is published, and how deployments are verified and protected.

## Design

Migrated verbatim from `openspec/specs/ci-deployment/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ci-deployment` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Production deploy job

The CI pipeline SHALL include a deploy job that deploys the stack to Azure, running only after the build, test, and format checks pass, and gated by the `production` environment.

#### Scenario: Deploy runs on merge to master

- **GIVEN** a push to `master` with passing CI checks
- **WHEN** the workflow runs
- **THEN** the deploy job starts after the build, test, and format job succeeds
- **AND** the deploy job requires approval from the `production` environment

#### Scenario: No deploy on pull requests

- **GIVEN** a pull request to `master`
- **WHEN** the workflow runs
- **THEN** no deploy job is executed

#### Scenario: Manual deploy

- **GIVEN** the workflow is triggered manually (`workflow_dispatch`) from `master`
- **WHEN** CI checks pass
- **THEN** the deploy job executes through the same approval gate

### Requirement: OIDC authentication

The deploy job SHALL authenticate to Azure using OpenID Connect workload identity federation via `azure/login`; the federated credential SHALL be bound to the `production` environment, and no long-lived Azure credentials SHALL be stored in the repository.

#### Scenario: CI authenticates to Azure

- **GIVEN** the deploy job has the OIDC token permission
- **WHEN** `azure/login` runs
- **THEN** the workflow exchanges its GitHub identity for Azure credentials
- **AND** the identity is scoped to the `production` environment
- **AND** no service principal secret is stored in the repository

### Requirement: Storefront publish stage

The production deploy job SHALL publish the WASM POS to Azure Static Web Apps after the API deployment and verification succeed, and SHALL verify the published storefront over HTTPS before the job reports success.

#### Scenario: Merge publishes the storefront

- **GIVEN** a push to `master` with passing CI checks and the deploy job approved
- **WHEN** the API deployment and verification succeed
- **THEN** the WASM POS is published to the SWA production environment
- **AND** the job verifies the storefront over HTTPS

#### Scenario: No publish without API success

- **GIVEN** the API deployment or its verification fails
- **WHEN** the deploy job runs
- **THEN** the SWA publish does not run
- **AND** the job fails

### Requirement: CORS origin resolved from the Static Web Apps resource

The `pos-origin` parameter SHALL be resolved from the live Static Web Apps resource on every run; the origin SHALL NOT come from a manually set GitHub secret.

#### Scenario: Origin follows the resource

- **WHEN** the deploy job runs
- **THEN** `pos-origin` is derived from the SWA resource's default hostname
- **AND** the API CORS allows that origin

#### Scenario: No POS_ORIGIN secret

- **GIVEN** the `production` GitHub environment
- **WHEN** the deploy job runs
- **THEN** it does not reference a `POS_ORIGIN` GitHub secret

### Requirement: Production values from GitHub secrets and variables

The deploy SHALL resolve all Azure settings and AppHost parameters from GitHub secrets and variables on every run, except `pos-origin`, which SHALL be resolved from the live Static Web Apps resource; no development fallback values SHALL be deployed, and deployment state SHALL NOT be cached between CI runs.

#### Scenario: Parameters resolved fresh on every run

- **GIVEN** the deploy job runs on a fresh CI runner
- **WHEN** `aspire deploy` executes
- **THEN** `Azure__*` settings and `Parameters__*` values are supplied from GitHub secrets and variables
- **AND** `Parameters__pos_origin` is resolved from the SWA resource
- **AND** no frozen values from previous runs are reused
- **AND** no development fallback values (e.g., `dev-secret-12345`, localhost URLs) appear in the deployed configuration

#### Scenario: Missing values fail the deployment

- **GIVEN** a required parameter or Azure setting is not supplied
- **WHEN** the deploy runs in non-interactive mode
- **THEN** the deployment fails with a clear error instead of prompting

### Requirement: Admin account provisioning

After deployment, the CI SHALL provision the production admin account through the store registration endpoint, using credentials from GitHub secrets; re-running the deployment SHALL be idempotent.

#### Scenario: Account created after deploy

- **WHEN** the workflow calls the store registration endpoint with owner credentials from secrets
- **THEN** a store is registered with a manager user for those credentials
- **AND** the credentials can log in through the authentication endpoint

#### Scenario: Redeploy is idempotent

- **GIVEN** the store and user already exist from a previous deployment
- **WHEN** the registration step runs again
- **THEN** the already-exists response is treated as success

### Requirement: Post-deploy verification

The deploy job SHALL verify the deployment before reporting success: the API health endpoint, a CORS preflight from the Static Web Apps origin, and a login with the provisioned credentials.

#### Scenario: Deployed API is verified

- **GIVEN** the deployment has completed
- **WHEN** the verification steps run
- **THEN** the API health endpoint returns healthy
- **AND** a CORS preflight from the SWA origin is allowed
- **AND** a login with the provisioned credentials returns a token

### Requirement: Accidental deploy prevention

Deployments SHALL be serialized and SHALL require approval; a new push SHALL NOT cancel an in-flight deployment.

#### Scenario: Deployments are serialized

- **GIVEN** a deployment is in progress
- **WHEN** another push to `master` occurs
- **THEN** the new deployment waits for the in-flight one
- **AND** the in-flight deployment is not cancelled

#### Scenario: Approval gate

- **GIVEN** the `production` environment requires reviewer approval
- **WHEN** the deploy job requests deployment
- **THEN** the deployment waits for approval before provisioning resources

### Verification checklist

- [ ] Production deploy job — scenarios below stay green
- [ ] OIDC authentication — scenarios below stay green
- [ ] Storefront publish stage — scenarios below stay green
- [ ] CORS origin resolved from the Static Web Apps resource — scenarios below stay green
- [ ] Production values from GitHub secrets and variables — scenarios below stay green
- [ ] Admin account provisioning — scenarios below stay green
- [ ] Post-deploy verification — scenarios below stay green
- [ ] Accidental deploy prevention — scenarios below stay green

