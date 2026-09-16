---
spec_id: swa-pos-publish-128
title: Swa POS Publish
status: implemented
created: 2026-09-16
---

# Spec: Swa POS Publish (swa-pos-publish-128)

## Purpose

# SWA POS Publish

Requirements for publishing the Blazor WASM POS to Azure Static Web Apps from CI: the build, the generated production configuration, the SPA navigation fallback, and the HTTPS smoke verification of the published storefront.

## Synopsis

The CI deploy job publishes the Blazor WASM POS build to the Azure Static Web Apps production environment after the API is deployed and verified, and only on pushes to `master` (never on pull requests). The served `appsettings.Production.json` is generated at deploy time with the deployed API FQDN as `ApiBaseUrl`; no production API URL is committed. The SWA serves the SPA root for unknown client-side routes, and the job verifies the result over HTTPS before reporting success: storefront root, a WASM framework asset, the `/login` deep link, and the served config's `ApiBaseUrl`. The deployment token is fetched at runtime from the SWA resource under the job's OIDC identity and is never stored in the repository or as a GitHub secret.

## Acceptance criteria

### Requirement: WASM POS published to Static Web Apps

The production deploy SHALL publish the Blazor WASM POS to the Azure Static Web Apps production (default) environment, targeting the main hostname of the SWA resource.

#### Scenario: Publish runs after API deployment

- **GIVEN** the deploy job has deployed and verified the API
- **WHEN** the workflow publishes the WASM build
- **THEN** the publish targets the SWA production environment (`--env production`)
- **AND** the site is reachable on the main SWA hostname

#### Scenario: No publish on pull requests

- **GIVEN** a pull request to `master`
- **WHEN** the workflow runs
- **THEN** no SWA publish is executed

### Requirement: Production configuration generated at deploy time

The WASM production configuration SHALL be generated from deploy-time values: the served `appsettings.Production.json` SHALL carry the API base URL of the just-deployed container app, and no production API URL SHALL be hardcoded in the repository.

#### Scenario: Served config matches the deployed API

- **GIVEN** the deploy job resolved the deployed API FQDN
- **WHEN** the WASM publish output is generated
- **THEN** the served `appsettings.Production.json` contains `ApiBaseUrl` equal to the deployed API FQDN

#### Scenario: No hardcoded production URL in the repository

- **GIVEN** the repository state
- **WHEN** searching for production API URLs in committed files
- **THEN** the committed `appsettings.Production.json` contains no production API URL

### Requirement: SPA navigation fallback

The SWA deployment SHALL serve the SPA root (`/index.html`) for unknown client-side routes so that direct navigation and refreshes resolve.

#### Scenario: Deep link resolves

- **GIVEN** a client-side route of the SPA (e.g. `/login`, `/pos`)
- **WHEN** the route is requested over HTTPS
- **THEN** the request is served by the SPA root

### Requirement: HTTPS smoke verification of the published storefront

The deploy job SHALL verify the published storefront over HTTPS before reporting success: the storefront root, the WASM framework assets, and the served production configuration.

#### Scenario: Storefront root and assets served

- **GIVEN** the publish to SWA completed
- **WHEN** the storefront root and a WASM framework asset are requested over HTTPS
- **THEN** both respond with HTTP 200

#### Scenario: Served config asserted

- **GIVEN** the publish to SWA completed
- **WHEN** `appsettings.Production.json` is requested from the storefront
- **THEN** its `ApiBaseUrl` equals the deployed API FQDN

#### Scenario: Smoke verification fails the deploy

- **WHEN** any smoke check fails (storefront root, WASM asset, `/login` deep link, or served config mismatch)
- **THEN** the deploy job SHALL fail instead of reporting success

### Requirement: Deployment token obtained from the resource

The SWA deployment token SHALL be obtained at runtime from the SWA resource under the deploy job's OIDC identity; no deployment token SHALL be stored in the repository or as a GitHub secret.

#### Scenario: Token fetched at runtime

- **WHEN** the publish step runs
- **THEN** the deployment token comes from `az staticwebapp secrets list`
- **AND** no deployment token exists in the repository or workflow configuration

### Verification checklist

- [ ] WASM POS published to Static Web Apps — scenarios below stay green
- [ ] Production configuration generated at deploy time — scenarios below stay green
- [ ] SPA navigation fallback — scenarios below stay green
- [ ] HTTPS smoke verification of the published storefront — scenarios below stay green
- [ ] Deployment token obtained from the resource — scenarios below stay green

