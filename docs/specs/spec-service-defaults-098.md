---
spec_id: service-defaults-098
title: Service Defaults
status: implemented
created: 2026-09-16
---

# Spec: Service Defaults (service-defaults-098)

## Purpose

Standardize shared .NET Aspire service defaults — OpenTelemetry, health checks, and service discovery — across all host projects via the `ServiceDefaults` project.

## Design

Migrated verbatim from `openspec/specs/service-defaults/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`service-defaults` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: ServiceDefaults provides OpenTelemetry configuration
The ServiceDefaults project SHALL configure OpenTelemetry tracing, metrics, and logging for all projects that reference it, using the standard `AddServiceDefaults()` extension method pattern from .NET Aspire.

#### Scenario: ServiceDefaults adds OpenTelemetry to the API host
- **WHEN** the API `Program.cs` calls `builder.AddServiceDefaults()`
- **THEN** OpenTelemetry is configured with tracing, metrics, and structured logging exporters

#### Scenario: ServiceDefaults adds OpenTelemetry to the Blazor host
- **WHEN** the Blazor `Program.cs` calls `builder.AddServiceDefaults()`
- **THEN** OpenTelemetry is configured for the Blazor WASM hosting project

### Requirement: ServiceDefaults provides health checks
The ServiceDefaults project SHALL register default health checks (ASP.NET Core health endpoint, database connectivity probe) and expose an `/health` endpoint.

#### Scenario: Health endpoint responds
- **WHEN** the API is running and a GET request is sent to `/health`
- **THEN** the response status is 200 OK

#### Scenario: Database health check reflects connection state
- **WHEN** PostgreSQL is accessible
- **THEN** the health check reports healthy
- **WHEN** PostgreSQL is unreachable
- **THEN** the health check reports unhealthy

### Requirement: ServiceDefaults configures service discovery
The ServiceDefaults project SHALL enable service discovery via .NET Aspire so that the API can discover and communicate with other services by name.

#### Scenario: API resolves Blazor URL via service discovery
- **WHEN** the API uses `http://blazor` as a base URL
- **THEN** Aspire resolves it to the correct Blazor instance at runtime

### Requirement: ServiceDefaults is referenced by all host projects
The ServiceDefaults project SHALL be referenced by `ArggonStores.Api`, `ArggonStores.Web`, and `ArggonStores.AppHost`.

#### Scenario: API project references ServiceDefaults
- **WHEN** the API `.csproj` is inspected
- **THEN** it contains a `ProjectReference` to `aspire/ArggonStores.ServiceDefaults/ArggonStores.ServiceDefaults.csproj`

### Verification checklist

- [ ] ServiceDefaults provides OpenTelemetry configuration — scenarios below stay green
- [ ] ServiceDefaults provides health checks — scenarios below stay green
- [ ] ServiceDefaults configures service discovery — scenarios below stay green
- [ ] ServiceDefaults is referenced by all host projects — scenarios below stay green

