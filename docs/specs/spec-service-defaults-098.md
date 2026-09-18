---
spec_id: service-defaults-098
title: Service Defaults
status: implemented
created: 2026-09-16
---

# Spec: Service Defaults (service-defaults-098)

## Purpose

Every host project needs the same observability, health-endpoint, and service-discovery plumbing; duplicating it per host guarantees drift. The `aspire/ArggonStores.ServiceDefaults` project centralizes that wiring behind the standard `AddServiceDefaults()` extension pattern. Scope: what ServiceDefaults itself configures — OpenTelemetry, default health endpoints, service discovery — and who references it. Database connectivity checks are deliberately NOT part of ServiceDefaults: they are capability-specific and owned by the API (see `api-health-checks-004`); ServiceDefaults only maps the endpoints.

## Synopsis

`AddServiceDefaults()` configures OpenTelemetry metrics (ASP.NET Core + HTTP client instrumentation) and tracing (ASP.NET Core, HTTP client, EF Core — exported via OTLP) plus OpenTelemetry logging with formatted messages and scopes, enables service discovery on `HttpClient` defaults, and registers a liveness `self` health check. `MapDefaultEndpoints()` maps `/health` and `/health/ready` (running all registered checks, 503 when any is unhealthy) and `/health/live` (no checks — always 200 while the process is alive, by design). Consumers resolve each other through service discovery: Blazor reads `ApiBaseUrl` or the injected `services__api__http__0`, and the API resolves the POS origin from `services__pos__http__0`. ServiceDefaults is referenced by `ArggonStores.Api` and `ArggonStores.AppHost`; the Blazor WASM client does not reference it (browser-hosted, no host pipeline).

## Acceptance criteria

### Requirement: ServiceDefaults provides OpenTelemetry configuration
The ServiceDefaults project SHALL configure OpenTelemetry tracing, metrics, and logging for all projects that reference it, using the standard `AddServiceDefaults()` extension method pattern from .NET Aspire.

#### Scenario: ServiceDefaults adds OpenTelemetry to the API host
- **WHEN** the API `Program.cs` calls `builder.AddServiceDefaults()`
- **THEN** metrics (ASP.NET Core, HTTP client) and tracing (ASP.NET Core, HTTP client, EF Core) are collected and exported via OTLP
- **AND** logging is emitted through OpenTelemetry with formatted messages and scopes

#### Scenario: ServiceDefaults configures the AppHost host
- **WHEN** a project referencing ServiceDefaults calls `AddServiceDefaults()`
- **THEN** the same telemetry and discovery defaults apply without per-project configuration

### Requirement: ServiceDefaults maps the default health endpoints
The ServiceDefaults project SHALL register a liveness `self` check and map `/health`, `/health/ready` (all registered checks), and `/health/live` (no checks — liveness only). Capability-specific checks (e.g., database connectivity) are owned by the host projects per `api-health-checks-004`.

#### Scenario: Health endpoint responds
- **WHEN** the API is running and a GET request is sent to `/health`
- **THEN** the response status is 200 OK while all registered checks are healthy

#### Scenario: Unhealthy registered check fails the aggregate endpoints
- **WHEN** any registered check reports unhealthy
- **THEN** `/health` and `/health/ready` respond with 503 and name the failing entry

#### Scenario: Liveness ignores dependencies by design
- **WHEN** a registered dependency check is unhealthy but the process is alive
- **THEN** `/health/live` still responds 200, because liveness must not restart a merely-degraded container

### Requirement: ServiceDefaults configures service discovery
The ServiceDefaults project SHALL enable service discovery so host projects resolve each other by resource name without hardcoded URLs.

#### Scenario: Blazor resolves the API URL via service discovery
- **WHEN** the Blazor host starts with an injected API reference
- **THEN** the API base URL resolves from configuration first and falls back to the service-discovery variable `services__api__http__0`

#### Scenario: API resolves the POS origin via service discovery
- **WHEN** the API needs the POS origin
- **THEN** it resolves it from the service-discovery variable `services__pos__http__0` when configured

### Requirement: ServiceDefaults is referenced by the host projects
The ServiceDefaults project SHALL be referenced by `ArggonStores.Api` and `ArggonStores.AppHost`; the Blazor WASM client project SHALL NOT reference it (it runs in the browser and has no host pipeline).

#### Scenario: API project references ServiceDefaults
- **WHEN** the API `.csproj` is inspected
- **THEN** it contains a `ProjectReference` to `aspire/ArggonStores.ServiceDefaults/ArggonStores.ServiceDefaults.csproj`

#### Scenario: Blazor client does not take a host-side dependency
- **WHEN** the Web `.csproj` is inspected
- **THEN** it contains no reference to ServiceDefaults

### Verification checklist

- [ ] ServiceDefaults provides OpenTelemetry configuration — `aspire/ArggonStores.ServiceDefaults/Extensions.cs` adds metrics/tracing with `AddOtlpExporter()` and OpenTelemetry logging; hosts call `AddServiceDefaults()`
- [ ] ServiceDefaults maps the default health endpoints — `/health` and `/health/ready` return 200 healthy and 503 when a check fails; `/health/live` returns 200 with `Predicate = _ => false`
- [ ] ServiceDefaults configures service discovery — `AddServiceDiscovery()` plus `ConfigureHttpClientDefaults`; Blazor falls back to `services__api__http__0`, API reads `services__pos__http__0`
- [ ] ServiceDefaults is referenced by the host projects — API and AppHost `.csproj` reference ServiceDefaults; Web `.csproj` does not

*Migrated from `openspec/specs/service-defaults/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
