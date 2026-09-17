---
spec_id: observability-065
title: Observability
status: implemented
created: 2026-09-16
---

# Spec: Observability (observability-065)

## Purpose

Operating a distributed POS + storefront system requires correlating requests end to end: ASP.NET Core and HttpClient instrumentation produce spans for every request, EF Core instrumentation ties database work to its HTTP request, and everything exports over OTLP to the Aspire Dashboard. This spec owns the OpenTelemetry wiring shared through `aspire/ArggonStores.ServiceDefaults` and each host's telemetry configuration.

## Synopsis

The API emits OpenTelemetry traces via `ServiceDefaults.ConfigureOpenTelemetry`: ASP.NET Core, HttpClient, and EF Core instrumentation plus an OTLP exporter, augmented by the API-specific `HubQueryStringRedactingProcessor` that strips SignalR query strings from spans. Logs flow to OTLP with formatted messages and scopes. The Aspire Dashboard displays the exported logs, traces, and the service topology (Postgres → API → frontends), and EF Core query spans appear as children of their HTTP request span.

## Acceptance criteria

### Requirement: API OpenTelemetry
The .NET API SHALL emit OpenTelemetry logs and traces.

#### Scenario: OTel packages configured
- **GIVEN** the API project
- **WHEN** I check `ArggonStores.Api.csproj` and `ArggonStores.ServiceDefaults`
- **THEN** they reference `OpenTelemetry.Exporter.OpenTelemetryProtocol`
- **AND** they reference `OpenTelemetry.Instrumentation.AspNetCore`
- **AND** they reference `OpenTelemetry.Instrumentation.Http` (and `OpenTelemetry.Instrumentation.EntityFrameworkCore` for query spans)

#### Scenario: Traces include HTTP spans
- **GIVEN** the API is running with OTel
- **WHEN** a request hits `GET /api/products`
- **THEN** a trace span is emitted with endpoint, method, and status code

#### Scenario: EF Core spans are children of the HTTP span
- **GIVEN** the API executes a database query during a request
- **WHEN** I view the trace in the dashboard
- **THEN** the EF Core query spans appear as child spans of the HTTP span

### Requirement: Sensitive data stays out of telemetry
Trace telemetry SHALL NOT carry SignalR connection query strings; the API registers `HubQueryStringRedactingProcessor` to redact them.

#### Scenario: Hub query strings redacted
- **WHEN** a SignalR hub request produces a span
- **THEN** the query string component of its URL is redacted before export

### Requirement: Aspire Dashboard displays telemetry
The Aspire Dashboard SHALL display the emitted telemetry.

#### Scenario: Dashboard auto-starts
- **GIVEN** `aspire run` is executed
- **WHEN** the orchestrator starts
- **THEN** the dashboard is available and opens automatically in the browser

#### Scenario: Logs visible
- **GIVEN** the API emits logs
- **WHEN** I open the dashboard
- **THEN** I can view structured logs from the services

#### Scenario: Traces visible
- **GIVEN** the API handles requests
- **WHEN** I open the dashboard traces view
- **THEN** distributed traces are displayed with span details

#### Scenario: Topology visible
- **GIVEN** all resources are running
- **WHEN** I open the dashboard structure view
- **THEN** a service dependency graph shows Postgres → API → Frontends

### Requirement: Trace correlation across service boundaries
Traces SHALL correlate across service boundaries.

#### Scenario: Service-to-service trace context
- **GIVEN** the AppHost-orchestrated services call each other via `HttpClient`
- **WHEN** I view the trace
- **THEN** the same trace ID appears in the caller's and the callee's spans (HttpClient + ASP.NET Core instrumentation propagate W3C trace context)

> **Known gap (decided — not pending work):** the Blazor WASM POS ships **no**
> OpenTelemetry instrumentation — `ArggonStores.Web` references no OTel packages,
> so no spans or logs are exported from the browser client, and the previously
> specified service names `arggonstores-api` / `arggonstores-pos` are not set
> anywhere (the dashboard shows the Aspire resource names `api` / `pos`).
> The Blazor-side telemetry requirement is not met by the code as shipped.
> Browser tracing was removed permanently by product decision (task-issue-24,
> 2026-09-17): the legacy scripts pointed at jsdelivr URLs that returned 404 and
> never loaded, no endpoint serves `/v1/traces`, and OTel JS browser
> instrumentation is still experimental. If frontend observability is wanted in
> the future, decide it in a single ADR together with
> `task-blazor-wasm-has-no-opentelemetry-observability-065`, and only once a
> production OTLP destination exists.

### Verification checklist

- [ ] API OpenTelemetry — assert OTel package references and that a request to `GET /api/products` yields an HTTP span with EF Core child spans
- [ ] Sensitive data stays out of telemetry — assert `HubQueryStringRedactingProcessor` is registered and hub query strings are absent from exported spans
- [ ] Aspire Dashboard displays telemetry — `aspire run`; view logs, traces, and the resource topology in the dashboard
- [ ] Trace correlation across service boundaries — trigger a service-to-service HTTP call; assert a shared trace ID across both services' spans (browser-originated correlation is out of scope by decision; see the decided-gap note above)

*Migrated from `openspec/specs/observability/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
