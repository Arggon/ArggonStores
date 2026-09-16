---
spec_id: dependency-security-048
title: Dependency Security
status: implemented
created: 2026-09-16
---

# Spec: Dependency Security (dependency-security-048)

## Purpose

# Dependency Security

Requirements ensuring the solution's dependency graph resolves to versions without known security vulnerabilities, that NuGet audit warnings (`NU1902`/`NU1903`) are absent from builds, and that the pinned upgrades preserve existing API behavior (Swagger document, telemetry export).

## Design

Migrated verbatim from `openspec/specs/dependency-security/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`dependency-security` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

The central package manifest SHALL pin security-relevant packages to versions at or above their advisory patched minimums.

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

The API SHALL continue serving its Swagger/OpenAPI document after the `Microsoft.OpenApi` upgrade.

#### Scenario: Swagger document is served
- **WHEN** the API is running and a GET request is sent to the Swagger JSON endpoint
- **THEN** the response status is 200
- **AND** the response body is a valid OpenAPI document

### Requirement: Telemetry export remains configured

The API and ServiceDefaults projects SHALL continue to reference and export via `OpenTelemetry.Exporter.OpenTelemetryProtocol` after the upgrade.

#### Scenario: OTLP exporter referenced in both host projects
- **WHEN** I inspect `ArggonStores.ServiceDefaults` and `ArggonStores.Api`
- **THEN** both projects reference `OpenTelemetry.Exporter.OpenTelemetryProtocol`
- **AND** the resolved version in the restored graph is `1.17.0`

### Verification checklist

- [ ] Dependency audit warnings absent — scenarios below stay green
- [ ] Security patches pinned centrally — scenarios below stay green
- [ ] OpenAPI document remains available — scenarios below stay green
- [ ] Telemetry export remains configured — scenarios below stay green

