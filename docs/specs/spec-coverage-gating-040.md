---
spec_id: coverage-gating-040
title: Coverage Gating
status: implemented
created: 2026-09-16
---

# Spec: Coverage Gating (coverage-gating-040)

## Purpose

Without a measured floor, coverage silently erodes as code is added faster than tests. This spec scopes the coverage mechanism: a single committed `coverlet.runsettings` makes local and CI runs measure the same assemblies (Domain, Application) in the same format, and the CI `Coverage gate` step turns those measurements into a hard build failure below the thresholds (Domain 70%, Application 50% line coverage). The gate is deliberately per-assembly — a high Domain number cannot mask a thin Application suite. The retry wrapper around the `Test` step is owned by `spec_id` ci-test-retry-033; the deployment pipeline is owned by `spec_id` ci-deployment-032.

*Provenance: migrated from `openspec/specs/coverage-gating/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

The repository root SHALL contain a `coverlet.runsettings` configuring the XPlat code coverage collector with cobertura output and the include filter `[ArggonStores.Domain]*,[ArggonStores.Application]*`. The CI `Coverage gate` step SHALL parse every `coverage.cobertura.xml` produced by the test run and fail the build when Domain line coverage is below 70% or Application line coverage is below 50%, and also when no coverage report exists at all. Coverage measurement SHALL exclude the E2E suite (owned by `spec_id` e2e-testing-050), and each retry attempt of the test step SHALL start from a clean slate so the gate only aggregates the successful attempt.

## Acceptance criteria

### Requirement: Coverage is collected with a reproducible configuration
The repository SHALL provide a `coverlet.runsettings` file at the repo root that defines the cobertura output format and the assemblies measured (Domain and Application).

#### Scenario: Coverage runsettings exists
- **WHEN** a developer or CI inspects the repository root
- **THEN** a `coverlet.runsettings` file exists defining the cobertura format and the Domain/Application include filters

#### Scenario: Coverage runsettings produces a cobertura report
- **WHEN** `dotnet test` runs with the `coverlet.runsettings`
- **THEN** a `coverage.cobertura.xml` report is produced containing per-assembly line coverage for Domain and Application

### Requirement: CI enforces per-assembly coverage thresholds
The CI pipeline SHALL fail the build when line coverage is below 70% for the Domain assembly or below 50% for the Application assembly.

#### Scenario: Domain coverage below 70% fails the build
- **WHEN** the measured Domain line coverage is below 70%
- **THEN** the CI coverage gate fails the build

#### Scenario: Application coverage below 50% fails the build
- **WHEN** the measured Application line coverage is below 50%
- **THEN** the CI coverage gate fails the build

#### Scenario: Coverage at or above thresholds passes
- **WHEN** Domain coverage is at or above 70% and Application coverage is at or above 50%
- **THEN** the CI coverage gate passes

#### Scenario: Missing coverage report fails the build
- **WHEN** the coverage gate finds no `coverage.cobertura.xml` report after the test step
- **THEN** the gate prints an error and fails the build rather than silently passing

### Verification checklist

- [ ] Coverage is collected with a reproducible configuration — scenarios below stay green
- [ ] CI enforces per-assembly coverage thresholds — scenarios below stay green

