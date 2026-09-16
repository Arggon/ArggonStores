---
spec_id: infrastructure-react-removal-054
title: Infrastructure React Removal
status: implemented
created: 2026-09-16
---

# Spec: Infrastructure React Removal (infrastructure-react-removal-054)

## Purpose

# React Removal

The deprecated React e-commerce frontend at src/web/ has been fully removed. The project now has a single frontend (Blazor WASM).

## Design

Migrated verbatim from `openspec/specs/infrastructure/react-removal.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`infrastructure-react-removal` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: src/web/ directory deleted

The entire src/web/ directory SHALL be deleted — all source files, configuration, build artifacts, and infrastructure files.

#### Scenario: src/web/ directory does not exist
- **GIVEN** the repository
- **WHEN** I check for src/web/
- **THEN** the directory does not exist

#### Scenario: No React source files remain
- **GIVEN** the repository
- **WHEN** I search for .tsx or .jsx files
- **THEN** zero matches are found anywhere in the repository

### Requirement: No orphaned React references in active source code

After deletion, no active source file (.cs, .csproj, .razor, .ts, .yaml) SHALL contain import/require statements or path references pointing to the deleted src/web/ directory.

#### Scenario: No broken imports in .NET projects
- **GIVEN** any .cs or .csproj file in src/api/
- **WHEN** I search for src/web
- **THEN** zero matches are found

#### Scenario: No broken references in Blazor project
- **GIVEN** any file in src/blazor/
- **WHEN** I search for src/web
- **THEN** zero matches are found

### Requirement: Active projects remain buildable

The deletion of src/web/ SHALL NOT break the build of any remaining project. Both the .NET API solution and the Blazor WASM project MUST compile successfully.

#### Scenario: .NET API solution builds
- **GIVEN** src/web/ has been deleted
- **WHEN** I run dotnet build on src/api/
- **THEN** the build succeeds with zero errors

#### Scenario: Blazor WASM project builds
- **GIVEN** src/web/ has been deleted
- **WHEN** I run dotnet build on src/blazor/ArggonStores.Web/
- **THEN** the build succeeds with zero errors

### Verification checklist

- [ ] src/web/ directory deleted — scenarios below stay green
- [ ] No orphaned React references in active source code — scenarios below stay green
- [ ] Active projects remain buildable — scenarios below stay green

