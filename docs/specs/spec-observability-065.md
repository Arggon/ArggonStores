---
spec_id: observability-065
title: Observability
status: implemented
created: 2026-09-16
---

# Spec: Observability (observability-065)

## Purpose

# Observability

Requirements for OpenTelemetry integration across the application stack.

## Design

Migrated verbatim from `openspec/specs/observability/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`observability` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: API OpenTelemetry
The .NET API SHALL emit OpenTelemetry logs and traces.

#### Scenario: OTel packages configured
- **GIVEN** the API project
- **WHEN** I check `ArggonStores.Api.csproj`
- **THEN** it references `OpenTelemetry.Exporter.OpenTelemetryProtocol`
- **AND** it references `OpenTelemetry.Instrumentation.AspNetCore`
- **AND** it references `OpenTelemetry.Instrumentation.Http`

#### Scenario: Traces include HTTP spans
- **GIVEN** the API is running with OTel
- **WHEN** a request hits `GET /api/products`
- **THEN** a trace span is emitted with endpoint, method, and status code

#### Scenario: Service name is set
- **GIVEN** the API OTel configuration
- **WHEN** telemetry is exported
- **THEN** the service name is "arggonstores-api"

### Requirement: Blazor OpenTelemetry
The Blazor WASM POS SHALL emit OpenTelemetry telemetry to the Aspire Dashboard.

#### Scenario: Blazor OTel configured
- **GIVEN** the Blazor WASM project
- **WHEN** it starts
- **THEN** OpenTelemetry is initialized with OTLP exporter
- **AND** service name is "arggonstores-pos"

#### Scenario: HTTP requests are traced
- **GIVEN** Blazor makes an API call
- **WHEN** `HttpClient` sends a request
- **THEN** a trace span is emitted with endpoint and status

### Requirement: Aspire Dashboard
The Aspire Dashboard SHALL display all telemetry.

#### Scenario: Dashboard auto-starts
- **GIVEN** `aspire run` is executed
- **WHEN** the orchestrator starts
- **THEN** the dashboard opens automatically in browser

#### Scenario: Logs visible
- **GIVEN** API and Blazor emit logs
- **WHEN** I open the dashboard
- **THEN** I can view structured logs from both services

#### Scenario: Traces visible
- **GIVEN** API handles requests
- **WHEN** I open the dashboard traces view
- **THEN** distributed traces are displayed with span details

#### Scenario: Topology visible
- **GIVEN** all resources are running
- **WHEN** I open the dashboard structure view
- **THEN** a service dependency graph shows Postgres → API → Frontends

### Requirement: Trace Correlation
Traces SHALL correlate across service boundaries.

#### Scenario: EF Core queries traced
- **GIVEN** the API executes a database query
- **WHEN** I view the trace
- **THEN** EF Core query spans appear as child spans of the HTTP span

#### Scenario: Distributed trace context
- **GIVEN** Blazor calls the API
- **WHEN** I view the trace
- **THEN** the same trace ID appears in both Blazor and API spans

### Verification checklist

- [ ] API OpenTelemetry — scenarios below stay green
- [ ] Blazor OpenTelemetry — scenarios below stay green
- [ ] Aspire Dashboard — scenarios below stay green
- [ ] Trace Correlation — scenarios below stay green

