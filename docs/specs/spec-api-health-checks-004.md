---
spec_id: api-health-checks-004
title: API Health Checks
status: implemented
created: 2026-09-16
---

# Spec: API Health Checks (api-health-checks-004)

## Purpose

Define health check endpoints for the API to support container orchestration, dependency monitoring, and Aspire Dashboard integration.

## Design

Migrated verbatim from `openspec/specs/api-health-checks/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`api-health-checks` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Health check endpoints
The API SHALL expose three health check endpoints: `/health/live`, `/health/ready`, and `/health`.

#### Scenario: Liveness endpoint returns healthy
- **WHEN** a GET request is sent to `/health/live`
- **THEN** the response SHALL have status 200 and body `{"status":"Healthy"}`

#### Scenario: Readiness endpoint checks PostgreSQL
- **WHEN** a GET request is sent to `/health/ready`
- **THEN** the response SHALL include the PostgreSQL health status

#### Scenario: Aggregate endpoint returns all checks
- **WHEN** a GET request is sent to `/health`
- **THEN** the response SHALL include status for all registered health checks

### Requirement: MercadoPago token validation
The system SHALL validate the MercadoPago AccessToken is configured on the readiness check.

#### Scenario: Token is configured
- **WHEN** MercadoPago AccessToken is set and not a placeholder
- **THEN** the MercadoPago health check SHALL return Healthy

#### Scenario: Token is missing
- **WHEN** MercadoPago AccessToken is null or empty
- **THEN** the MercadoPago health check SHALL return Degraded

#### Scenario: Token is a placeholder
- **WHEN** MercadoPago AccessToken matches known placeholder patterns
- **THEN** the MercadoPago health check SHALL return Degraded

### Requirement: PostgreSQL connectivity check
The system SHALL verify database connectivity via the Npgsql health check.

#### Scenario: Database is reachable
- **WHEN** PostgreSQL is accepting connections
- **THEN** the PostgreSQL health check SHALL return Healthy

#### Scenario: Database is unreachable
- **WHEN** PostgreSQL is not accepting connections
- **THEN** the PostgreSQL health check SHALL return Unhealthy

### Requirement: Aspire Dashboard integration
The AppHost SHALL expose the API health endpoint to the Aspire Dashboard.

#### Scenario: Health check registered in AppHost
- **WHEN** the API resource is configured in AppHost
- **THEN** it SHALL include `.WithHttpHealthCheck("/health")`
- **THEN** the Aspire Dashboard SHALL display health status for the API resource

### Verification checklist

- [ ] Health check endpoints — scenarios below stay green
- [ ] MercadoPago token validation — scenarios below stay green
- [ ] PostgreSQL connectivity check — scenarios below stay green
- [ ] Aspire Dashboard integration — scenarios below stay green

