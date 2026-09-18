---
spec_id: ci-deployment-032
title: CI Deployment
status: implemented
created: 2026-09-16
---

# Spec: CI Deployment (ci-deployment-032)

## Purpose

Merging to `master` must produce a verified production deployment without manual infrastructure steps or long-lived credentials. Scope: the `deploy` job in `.github/workflows/ci.yml` — when it runs, how it authenticates, where production values come from, how the WASM storefront is published, and how the deployment is verified and protected. Invariants: deploys are serialized and approval-gated, parameters are resolved fresh from the environment on every run, and a failed API deployment never publishes the storefront.

## Synopsis

The CI workflow's `deploy` job runs only on pushes (and manual dispatches) to `master`, after the `ci` job (build, tests with retry, coverage gate, format check) succeeds, gated by the `production` GitHub environment; a new push waits for an in-flight deployment instead of cancelling it (`cancel-in-progress: false`). The job authenticates to Azure via OIDC workload identity federation (`azure/login` with `id-token: write`), resolves `pos-origin` from the live Static Web Apps resource, and runs `aspire deploy --non-interactive` with all `Azure__*` and `Parameters__*` values from GitHub secrets and variables — a missing value fails the deployment instead of prompting. After deploying, the job runs the `db-scripts` ACA job, verifies `/health/ready` and `/health/live` over HTTPS, checks a CORS preflight from the SWA origin (204 with an `access-control-allow-origin` header), provisions the admin account through `/api/stores/register` (idempotently treating "already exists" as success), and smoke-tests login. Only after the API deployment and verification succeed does the job publish the WASM POS to Static Web Apps and verify the storefront over HTTPS (fresh `appsettings.Production.json`, Blazor framework files, `/login`).

## Acceptance criteria

### Requirement: Production deploy job

The CI pipeline SHALL include a deploy job that deploys the stack to Azure, running only after the `ci` job (build, test, coverage gate, format check) succeeds, and gated by the `production` environment.

#### Scenario: Deploy runs on merge to master

- **GIVEN** a push to `master` with passing CI checks
- **WHEN** the workflow runs
- **THEN** the deploy job starts after the `ci` job succeeds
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

- **GIVEN** the deploy job has the OIDC token permission (`id-token: write`)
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
- **AND** the job verifies the storefront over HTTPS (fresh `appsettings.Production.json` with the deployed API base URL, `blazor.webassembly.js`, and `/login` reachable)

#### Scenario: No publish without API success

- **GIVEN** the API deployment or its verification fails
- **WHEN** the deploy job runs
- **THEN** the SWA publish does not run
- **AND** the job fails

### Requirement: CORS origin resolved from the Static Web Apps resource

The `pos-origin` parameter SHALL be resolved from the live Static Web Apps resource on every run; the origin SHALL NOT come from a manually set GitHub secret.

#### Scenario: Origin follows the resource

- **WHEN** the deploy job runs
- **THEN** `pos-origin` is derived from the SWA resource's default hostname (`az staticwebapp show ... --query defaultHostname`)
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
- **WHEN** `aspire deploy --non-interactive` runs
- **THEN** the deployment fails with a clear error instead of prompting

### Requirement: Admin account provisioning

After deployment, the CI SHALL provision the production admin account through the store registration endpoint, using credentials from GitHub secrets; re-running the deployment SHALL be idempotent.

#### Scenario: Account created after deploy

- **WHEN** the workflow calls `/api/stores/register` with owner credentials from secrets
- **THEN** a store is registered with a manager user for those credentials (HTTP 201)
- **AND** the credentials can log in through `/api/auth/login`

#### Scenario: Redeploy is idempotent

- **GIVEN** the store and user already exist from a previous deployment
- **WHEN** the registration step runs again
- **THEN** the `400` "already exists" response is treated as success

#### Scenario: Registration failure fails the job

- **GIVEN** the registration endpoint returns any status other than `201` or `400` with "already exists"
- **WHEN** the provisioning step runs
- **THEN** the step logs the response body and fails the deploy job

### Requirement: Post-deploy verification

The deploy job SHALL verify the deployment before reporting success: the API readiness and liveness endpoints, a CORS preflight from the Static Web Apps origin, and a login with the provisioned credentials.

#### Scenario: Deployed API is verified

- **GIVEN** the deployment has completed
- **WHEN** the verification steps run
- **THEN** `GET /health/ready` and `GET /health/live` return success over HTTPS
- **AND** a CORS preflight from the SWA origin returns `204` with an `access-control-allow-origin` header
- **AND** a login with the provisioned credentials returns a token (`accessToken` present in the response)

### Requirement: Accidental deploy prevention

Deployments SHALL be serialized and SHALL require approval; a new push SHALL NOT cancel an in-flight deployment.

#### Scenario: Deployments are serialized

- **GIVEN** a deployment is in progress
- **WHEN** another push to `master` occurs
- **THEN** the new deployment waits for the in-flight one
- **AND** the in-flight deployment is not cancelled (`cancel-in-progress: false` on the deploy concurrency group)

#### Scenario: Approval gate

- **GIVEN** the `production` environment requires reviewer approval
- **WHEN** the deploy job requests deployment
- **THEN** the deployment waits for approval before provisioning resources

### Verification checklist

- [ ] Production deploy job — `ci.yml` deploy job has `if: github.ref == 'refs/heads/master' && github.event_name != 'pull_request'`, `needs: ci`, and `environment: production`
- [ ] OIDC authentication — deploy job uses `azure/login` with `client-id`/`tenant-id`/`subscription-id` secrets and `id-token: write`, no client secret
- [ ] Storefront publish stage — SWA publish and storefront smoke steps run only after the API verification steps succeed
- [ ] CORS origin resolved from the Static Web Apps resource — `Resolve SWA origin` step queries `az staticwebapp show` and no `POS_ORIGIN` secret is referenced
- [ ] Production values from GitHub secrets and variables — every `Azure__*`/`Parameters__*` value in the deploy step maps to `${{ secrets.* }}`/`${{ vars.* }}` or the derived `POS_ORIGIN`
- [ ] Admin account provisioning — `/api/stores/register` call accepts `201` or `400` "already exists"; any other response exits non-zero
- [ ] Post-deploy verification — steps assert `/health/ready`, `/health/live`, a `204` CORS preflight with `access-control-allow-origin`, and a login returning `accessToken`
- [ ] Accidental deploy prevention — deploy job concurrency is `group: deploy-${{ github.ref }}`, `cancel-in-progress: false`

*Migrated from `openspec/specs/ci-deployment/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
