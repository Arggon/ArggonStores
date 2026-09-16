---
spec_id: dependency-security-048
title: Dependency Security
status: implemented
created: 2026-09-16
---

# Spec: Dependency Security (dependency-security-048)

## Purpose

The solution's dependency graph must resolve to versions without known security vulnerabilities: NuGet's audit (warnings `NU1902`/`NU1903`) must stay silent on every build, and security-driven version pins must live centrally in `Directory.Packages.props` so no project can silently restore a vulnerable transitive version. Upgrades must preserve observable behavior (Swagger document, telemetry export).

## Synopsis

The solution builds with no `NU1902`/`NU1903` warnings and `dotnet list package --vulnerable` reports no advisories. `Directory.Packages.props` pins `Microsoft.OpenApi` to `2.12.0`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` to `1.17.0`, and `AngleSharp` to `1.7.0` — all at or above their advisory patched minimums — and the API declares its direct `Microsoft.OpenApi` dependency explicitly. The Swagger/OpenAPI document remains served in Development, and both the API and `ArggonStores.ServiceDefaults` keep exporting telemetry via the OTLP exporter.

## Acceptance criteria

### Requirement: Dependency audit warnings absent
The solution SHALL build without NuGet audit warnings (`NU1902`/`NU1903`) for any package.

#### Scenario: Vulnerability audit over the solution
- **WHEN** I run `dotnet list ArggonStores.slnx package --include-transitive --vulnerable`
- **THEN** no advisory is reported for any package in the solution

#### Scenario: Build output is clean
- **WHEN** I run `dotnet build` on the solution
- **THEN** the output contains no `NU1902` or `NU1903` warnings for any package

### Requirement: Security patches pinned centrally
The central package manifest (`Directory.Packages.props`) SHALL pin security-relevant packages to versions at or above their advisory patched minimums.

#### Scenario: Microsoft.OpenApi is pinned to a patched version
- **WHEN** I inspect `Directory.Packages.props`
- **THEN** a `PackageVersion` for `Microsoft.OpenApi` at `2.12.0` exists
- **AND** the resolved version in the restored graph is `>= 2.7.5`

#### Scenario: OTLP exporter is pinned to a patched version
- **WHEN** I inspect `Directory.Packages.props`
- **THEN** a `PackageVersion` for `OpenTelemetry.Exporter.OpenTelemetryProtocol` at `1.17.0` exists
- **AND** the resolved version in the restored graph is `>= 1.15.3`

#### Scenario: AngleSharp is pinned to a patched version
- **WHEN** I inspect `Directory.Packages.props`
- **THEN** a `PackageVersion` for `AngleSharp` at `1.7.0` exists
- **AND** the resolved version in the restored graph is `>= 1.5.0`

#### Scenario: Api declares its direct OpenAPI dependency
- **WHEN** I inspect `src/api/ArggonStores.Api/ArggonStores.Api.csproj`
- **THEN** it declares a `PackageReference` to `Microsoft.OpenApi`

### Requirement: OpenAPI document remains available
The API SHALL continue serving its Swagger/OpenAPI document in the Development environment after the `Microsoft.OpenApi` upgrade.

#### Scenario: Swagger document is served
- **WHEN** the API is running in Development and a GET request is sent to the Swagger JSON endpoint
- **THEN** the response status is 200
- **AND** the response body is a valid OpenAPI document

#### Scenario: Swagger is not exposed outside Development
- **WHEN** the API runs in a non-Development environment
- **THEN** the Swagger endpoints SHALL NOT be served

### Requirement: Telemetry export remains configured
The API and ServiceDefaults projects SHALL continue to reference and export via `OpenTelemetry.Exporter.OpenTelemetryProtocol` after the upgrade.

#### Scenario: OTLP exporter referenced in both host projects
- **WHEN** I inspect `ArggonStores.ServiceDefaults` and `ArggonStores.Api`
- **THEN** both projects reference `OpenTelemetry.Exporter.OpenTelemetryProtocol`
- **AND** the resolved version in the restored graph is `1.17.0`

### Verification checklist

- [ ] Dependency audit warnings absent — run the vulnerable-package listing and a clean build; no advisories, no NU1902/NU1903
- [ ] Security patches pinned centrally — inspect `Directory.Packages.props` pins (2.12.0 / 1.17.0 / 1.7.0) and the API's direct `Microsoft.OpenApi` reference
- [ ] OpenAPI document remains available — fetch the Swagger JSON in Development (200, valid document); assert absence outside Development
- [ ] Telemetry export remains configured — assert OTLP exporter references in both host projects resolving to 1.17.0

*Migrated from `openspec/specs/dependency-security/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
