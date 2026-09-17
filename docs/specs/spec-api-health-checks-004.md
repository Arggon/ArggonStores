---
spec_id: api-health-checks-004
title: API Health Checks
status: implemented
created: 2026-09-16
---

# Spec: API Health Checks (api-health-checks-004)

## Purpose

Container orchestration and the Aspire Dashboard need machine-readable signals that separate "the process is alive" from "the API can do its job". The API exposes partitioned health endpoints so liveness (database reachable), readiness (payment provider usable), and process/POS reachability can be monitored and gated independently, without one failing dependency taking the whole service out of rotation.

## Synopsis

The API registers four health checks — `PostgreSQL`, `mercado_pago`, `api` (always healthy), and `pos` — and maps them onto three endpoints: `/health/live` runs only the PostgreSQL check, `/health/ready` runs only the MercadoPago check, and `/health` runs the `api` and `pos` checks. Every endpoint responds with a detailed JSON body (`status`, `timestamp`, and per-check `entries` with status, description, and `checkedAt`), returns 200 when the selected checks are healthy or degraded, and 503 when any selected check is unhealthy. The MercadoPago check aggregates per-store credentials: healthy when no store has MercadoPago enabled, degraded when an enabled store has a missing, placeholder, or undecryptable token, and unhealthy when the settings query itself fails. The AppHost gates the API resource on `/health/ready` via `WithHttpHealthCheck`.

## Acceptance criteria

### Requirement: Partitioned health endpoints
The API SHALL expose `/health/live`, `/health/ready`, and `/health`, each running a distinct subset of the registered checks and responding with a detailed JSON report.

#### Scenario: Liveness endpoint checks PostgreSQL only
- **GIVEN** PostgreSQL is accepting connections
- **WHEN** a GET request is sent to `/health/live`
- **THEN** the response SHALL have status 200
- **AND** the body SHALL report the `PostgreSQL` entry with status `Healthy`

#### Scenario: Readiness endpoint checks MercadoPago only
- **WHEN** a GET request is sent to `/health/ready`
- **THEN** only the `mercado_pago` check SHALL run
- **AND** the body SHALL include the `mercado_pago` entry status

#### Scenario: Aggregate endpoint checks process and POS
- **WHEN** a GET request is sent to `/health`
- **THEN** the response SHALL include entries for the `api` and `pos` checks only

#### Scenario: Unhealthy dependency fails the endpoint
- **WHEN** any check selected by an endpoint reports `Unhealthy`
- **THEN** the endpoint SHALL respond with status 503 and the report body SHALL mark that entry `Unhealthy`

### Requirement: MercadoPago readiness aggregates per-store credentials
The `mercado_pago` check SHALL evaluate the MercadoPago credentials of every store with MercadoPago enabled in `StoreSettings`, and SHALL report `Healthy` when no enabled store is misconfigured.

#### Scenario: No enabled stores
- **WHEN** no store has MercadoPago enabled
- **THEN** the check SHALL return `Healthy` (the provider behaves as disabled)

#### Scenario: Enabled store with missing, placeholder, or undecryptable token
- **WHEN** an enabled store has no access token, a placeholder token, or a token that cannot be decrypted
- **THEN** the check SHALL return `Degraded` and its description SHALL identify each misconfigured store

#### Scenario: Settings query failure
- **WHEN** the underlying database query fails
- **THEN** the check SHALL return `Unhealthy`

### Requirement: PostgreSQL connectivity check
The `PostgreSQL` check SHALL verify database connectivity via `Database.CanConnectAsync`.

#### Scenario: Database is reachable
- **WHEN** PostgreSQL is accepting connections
- **THEN** the check SHALL return `Healthy`

#### Scenario: Database is unreachable
- **WHEN** PostgreSQL is not accepting connections or the connectivity probe throws
- **THEN** the check SHALL return `Unhealthy`

### Requirement: POS reachability check
The `pos` check SHALL probe the configured POS URL and SHALL NOT fail when no POS URL is configured.

#### Scenario: POS URL not configured
- **WHEN** no POS base URL is configured
- **THEN** the check SHALL return `Healthy` with a description noting the check was skipped

#### Scenario: POS unreachable
- **WHEN** the POS URL returns a non-success status or the probe throws
- **THEN** the check SHALL return `Unhealthy` with the failure in its description

### Requirement: AppHost gates the API on readiness
The AppHost SHALL expose the API's readiness endpoint to the Aspire Dashboard.

#### Scenario: Health check registered in AppHost
- **WHEN** the API resource is configured in AppHost
- **THEN** it SHALL include `.WithHttpHealthCheck("/health/ready")`
- **AND** the Aspire Dashboard SHALL display health status for the API resource

### Verification checklist

- [ ] Partitioned health endpoints — GET each endpoint; assert the selected check subsets, JSON report shape, 200 vs 503
- [ ] MercadoPago readiness aggregates per-store credentials — run with zero enabled stores (Healthy), one misconfigured store (Degraded), and a failing query (Unhealthy)
- [ ] PostgreSQL connectivity check — run against a reachable and an unreachable database
- [ ] POS reachability check — run with no POS URL (Healthy/skip) and an unreachable URL (Unhealthy)
- [ ] AppHost gates the API on readiness — AppHost configures `.WithHttpHealthCheck("/health/ready")`

*Migrated from `openspec/specs/api-health-checks/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
