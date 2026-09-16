---
spec_id: infrastructure-aspire-cleanup-052
title: Infrastructure Aspire Cleanup
status: implemented
created: 2026-09-16
---

# Spec: Infrastructure Aspire Cleanup (infrastructure-aspire-cleanup-052)

## Purpose

# Aspire Cleanup

Remove all React/Vite resource declarations from the .NET Aspire AppHost. The AppHost SHALL only orchestrate PostgreSQL, the .NET API, and the Blazor WASM POS.

## Design

Migrated verbatim from `openspec/specs/infrastructure/aspire-cleanup.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`infrastructure-aspire-cleanup` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Remove AddViteApp resource from AppHost

The AppHost entry point (src/api/AppHost/Program.cs) SHALL NOT contain any reference to AddViteApp(). The entire React E-commerce (Vite) section including the web variable declaration MUST be removed.

#### Scenario: No AddViteApp call in Program.cs
- **GIVEN** the AppHost Program.cs source file
- **WHEN** I search for AddViteApp
- **THEN** zero matches are found

#### Scenario: No web variable declared
- **GIVEN** the AppHost Program.cs source file
- **WHEN** I search for var web
- **THEN** zero matches are found

#### Scenario: AppHost still declares postgres, api, and pos
- **GIVEN** the AppHost Program.cs source file
- **WHEN** I read the file
- **THEN** it contains AddPostgres, AddProject for API, and AddProject for Blazor

### Requirement: Remove Aspire.Hosting.JavaScript package reference

The AppHost project file (src/api/AppHost/AppHost.csproj) SHALL NOT reference the Aspire.Hosting.JavaScript NuGet package.

#### Scenario: No JavaScript hosting package
- **GIVEN** the AppHost.csproj file
- **WHEN** I search for Aspire.Hosting.JavaScript
- **THEN** zero matches are found

#### Scenario: Other Aspire packages preserved
- **GIVEN** the AppHost.csproj file
- **WHEN** I read the PackageReference items
- **THEN** Aspire.Hosting.AppHost and Aspire.Hosting.PostgreSQL are still present

### Requirement: AppHost compiles and runs successfully

After removing React references, the AppHost project SHALL compile without errors and start successfully, orchestrating only PostgreSQL, API, and Blazor POS.

#### Scenario: AppHost compiles
- **GIVEN** the modified AppHost project
- **WHEN** I run dotnet build on src/api/AppHost/
- **THEN** the build succeeds with zero errors

#### Scenario: AppHost starts with 3 resources
- **GIVEN** the AppHost is started via dotnet run
- **WHEN** the Aspire dashboard loads
- **THEN** exactly 3 application resources are listed: postgres, api, pos
- **AND** no web/vite resource appears

### Verification checklist

- [ ] Remove AddViteApp resource from AppHost — scenarios below stay green
- [ ] Remove Aspire.Hosting.JavaScript package reference — scenarios below stay green
- [ ] AppHost compiles and runs successfully — scenarios below stay green

