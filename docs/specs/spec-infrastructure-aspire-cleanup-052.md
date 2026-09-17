---
spec_id: infrastructure-aspire-cleanup-052
title: Infrastructure Aspire Cleanup
status: implemented
created: 2026-09-16
---

# Spec: Infrastructure Aspire Cleanup (infrastructure-aspire-cleanup-052)

## Purpose

This is a completed-refactor record: the AppHost once declared the deprecated React/Vite e-commerce frontend as an orchestrated resource; those declarations had to be removed so the Aspire dashboard, the deployment manifest, and the local dev topology describe only the real stack. Today the spec is the invariant guard that the AppHost orchestrates PostgreSQL, the .NET API, and the Blazor WASM POS — and nothing else.

## Synopsis

The AppHost (`aspire/ArggonStores.AppHost/Program.cs`) contains no `AddViteApp()` call, no `web` resource variable, and the AppHost project does not reference the `Aspire.Hosting.JavaScript` package. The AppHost declares PostgreSQL (with pgAdmin), the `api` project, the `pos` project, and the manual `db-scripts` job — no web/vite resource exists. The AppHost compiles and starts, and the dashboard shows exactly these resources with no frontend other than the Blazor WASM POS.

## Acceptance criteria

### Requirement: No Vite/React resource in the AppHost

The AppHost entry point (`aspire/ArggonStores.AppHost/Program.cs`) SHALL NOT contain any reference to `AddViteApp()`, and the former React e-commerce (Vite) section including its `web` variable declaration SHALL NOT exist.

#### Scenario: No AddViteApp call in Program.cs
- **GIVEN** the AppHost Program.cs source file
- **WHEN** I search for AddViteApp
- **THEN** zero matches are found

#### Scenario: No web variable declared
- **GIVEN** the AppHost Program.cs source file
- **WHEN** I search for the former `var web = builder.AddViteApp...` declaration
- **THEN** zero matches are found

#### Scenario: AppHost still declares postgres, api, and pos
- **GIVEN** the AppHost Program.cs source file
- **WHEN** I read the file
- **THEN** it contains AddPostgres, AddProject for API, and AddProject for Blazor

### Requirement: No Aspire.Hosting.JavaScript package reference

The AppHost project file (`aspire/ArggonStores.AppHost/AppHost.csproj`) SHALL NOT reference the `Aspire.Hosting.JavaScript` NuGet package.

#### Scenario: No JavaScript hosting package
- **GIVEN** the AppHost.csproj file
- **WHEN** I search for Aspire.Hosting.JavaScript
- **THEN** zero matches are found

#### Scenario: Hosting packages for the active stack preserved
- **GIVEN** the AppHost.csproj file
- **WHEN** I read the PackageReference items
- **THEN** `Aspire.Hosting.PostgreSQL` and the Azure hosting packages are still present

### Requirement: AppHost compiles and runs successfully

The AppHost project SHALL compile without errors and start successfully, orchestrating only PostgreSQL, API, and Blazor POS (plus the manual `db-scripts` job).

#### Scenario: AppHost compiles
- **GIVEN** the AppHost project
- **WHEN** I run `dotnet build` on the root solution
- **THEN** the build succeeds with zero errors

#### Scenario: Dashboard shows only the active resources
- **GIVEN** the AppHost is started via `aspire start`
- **WHEN** the Aspire dashboard loads
- **THEN** the application resources listed are postgres, api, and pos (plus the manual db-scripts job)
- **AND** no web/vite resource appears

### Verification checklist

- [ ] No Vite/React resource in the AppHost — `grep -i "vite\|AddViteApp" aspire/ArggonStores.AppHost/Program.cs` returns nothing; postgres/api/pos declarations present
- [ ] No Aspire.Hosting.JavaScript package reference — `grep Aspire.Hosting.JavaScript aspire/ArggonStores.AppHost/AppHost.csproj` returns nothing
- [ ] AppHost compiles and runs successfully — `dotnet build` succeeds; `aspire start` dashboard lists only postgres, api, pos (+ db-scripts job)

*Migrated from `openspec/specs/infrastructure/aspire-cleanup.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`. Historical refactor-completion record (React removal, pre-2026); retained as an invariant guard.*
