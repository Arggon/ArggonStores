---
spec_id: coverage-gating-040
title: Coverage Gating
status: implemented
created: 2026-09-16
---

# Spec: Coverage Gating (coverage-gating-040)

## Purpose

Reproducible coverlet configuration (`coverlet.runsettings`) and a CI gate enforcing per-assembly coverage thresholds (Domain >=70%, Application >=50%).

## Design

Migrated verbatim from `openspec/specs/coverage-gating/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`coverage-gating` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

### Verification checklist

- [ ] Coverage is collected with a reproducible configuration — scenarios below stay green
- [ ] CI enforces per-assembly coverage thresholds — scenarios below stay green

