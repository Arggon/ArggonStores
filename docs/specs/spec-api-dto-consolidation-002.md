---
spec_id: api-dto-consolidation-002
title: API DTO Consolidation
status: implemented
created: 2026-09-16
---

# Spec: API DTO Consolidation (api-dto-consolidation-002)

## Purpose

Migrate the API layer to consume DTOs from `ArggonStores.Shared` instead of local `Application/DTOs/` duplicates, remove the inverted API-to-Blazor project reference, and ensure API controllers and services use Shared types.

## Design

Migrated verbatim from `openspec/specs/api-dto-consolidation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`api-dto-consolidation` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: API references Shared project

`ArggonStores.Application.csproj` SHALL add a `<ProjectReference>` to `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj`.

#### Scenario: Project reference exists
- **WHEN** inspecting `ArggonStores.Application.csproj`
- **THEN** it SHALL contain `<ProjectReference Include="..\..\shared\ArggonStores.Shared\ArggonStores.Shared.csproj" />`

### Requirement: Duplicate DTOs removed from Application/DTOs/

All DTO types in `ArggonStores.Application/DTOs/` that are now defined in Shared SHALL be removed. API-only DTOs (requests not shared with Blazor) SHALL remain.

#### Scenario: Duplicate files deleted
- **WHEN** listing files in `ArggonStores.Application/DTOs/`
- **THEN** files that correspond to Shared types SHALL be deleted
- **AND** remaining files SHALL only include API-specific types like `SearchRequest`, `LogoutRequest`, `RefreshRequest`

#### Scenario: Application layer uses Shared types
- **WHEN** `dotnet build` runs on `ArggonStores.Application.csproj`
- **THEN** all imports SHALL resolve Shared types instead of deleted local types
- **AND** the build SHALL pass with no errors

### Requirement: Inverted API → Blazor reference removed

`ArggonStores.Api.csproj` SHALL remove the `<ProjectReference>` to `ArggonStores.Web.csproj`.

#### Scenario: No Web reference in Api.csproj
- **WHEN** inspecting `ArggonStores.Api.csproj`
- **THEN** there SHALL be no `<ProjectReference>` to any Blazor project

#### Scenario: API builds without Web reference
- **WHEN** `dotnet build` runs on `ArggonStores.Api.csproj`
- **THEN** it SHALL produce no errors related to missing Blazor references

### Requirement: Services in Application use Shared DTOs

Service classes in `ArggonStores.Application.Services` SHALL use Shared types for their method signatures and return types.

#### Scenario: StoreService returns shared StoreDto
- **WHEN** inspecting `StoreService.GetAllAsync()` signature
- **THEN** the return type SHALL reference `ArggonStores.Shared.StoreDto`
- **AND** not reference `ArggonStores.Application.DTOs.StoreDto`

### Requirement: API controllers use Shared DTOs

Controller action parameters and return types in `ArggonStores.Api.Controllers` SHALL use Shared types.

#### Scenario: Controller uses shared LoginRequest
- **WHEN** inspecting `AuthController.Login(LoginRequest request)`
- **THEN** the `LoginRequest` parameter SHALL resolve from `ArggonStores.Shared`

### Verification checklist

- [ ] API references Shared project — scenarios below stay green
- [ ] Duplicate DTOs removed from Application/DTOs/ — scenarios below stay green
- [ ] Inverted API → Blazor reference removed — scenarios below stay green
- [ ] Services in Application use Shared DTOs — scenarios below stay green
- [ ] API controllers use Shared DTOs — scenarios below stay green

